using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.Sms;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Customers.Auth.Commands.RequestCustomerOtp;

public record RequestCustomerOtpCommand(
    string PhoneNumber,
    string? RequestIp = null,
    string? PersianName = null,
    bool AllowDevBypass = false) : IRequest<RequestCustomerOtpResultDto>;

public record RequestCustomerOtpResultDto(
    bool Sent,
    string PhoneNumber,
    int ExpiresInSeconds,
    int RetryAfterSeconds,
    string Message,
    bool IsRateLimited = false,
    string? DevOtpCode = null);

public class RequestCustomerOtpCommandValidator : AbstractValidator<RequestCustomerOtpCommand>
{
    public RequestCustomerOtpCommandValidator()
    {
        RuleFor(command => command.PhoneNumber)
            .Must(phone => SmsTextUtilities.NormalizeMobile(phone) is not null)
            .WithMessage("شماره موبایل معتبر وارد کنید (مثلاً 09123456789).");
    }
}

public class RequestCustomerOtpCommandHandler(
    IApplicationDbContext dbContext,
    ISmsGateway smsGateway) : IRequestHandler<RequestCustomerOtpCommand, RequestCustomerOtpResultDto>
{
    private const int SlidingWindowMinutes = 15;
    private const int MaxRequestsPerWindow = 5;

    public async Task<RequestCustomerOtpResultDto> Handle(
        RequestCustomerOtpCommand request,
        CancellationToken cancellationToken)
    {
        var smsMobile = SmsTextUtilities.NormalizeMobile(request.PhoneNumber);
        var phone = CustomerLoginRules.NormalizePhone(request.PhoneNumber);
        if (smsMobile is null || !CustomerLoginRules.IsValidPhone(phone))
        {
            return new RequestCustomerOtpResultDto(
                Sent: false,
                PhoneNumber: phone,
                ExpiresInSeconds: 0,
                RetryAfterSeconds: 0,
                Message: "شماره موبایل معتبر وارد کنید (مثلاً 09123456789).");
        }

        // Always capture & preserve the entered phone number in BOTH Customers and SmsContacts
        // so the cafe never loses customer phone numbers even if verification is abandoned.
        var customer = await CustomerDirectoryService.ResolveCustomerAsync(
            dbContext,
            customerName: request.PersianName,
            phone,
            "online",
            cancellationToken);

        if (customer is null)
        {
            return new RequestCustomerOtpResultDto(
                Sent: false,
                PhoneNumber: phone,
                ExpiresInSeconds: 0,
                RetryAfterSeconds: 0,
                Message: "ثبت شماره موبایل ناموفق بود.");
        }

        // CustomerDirectoryService.ResolveCustomerAsync already syncs the mobile
        // into SmsContacts (checking both .Local and DB) — do not insert a duplicate.
        await dbContext.SaveChangesAsync(cancellationToken);

        if (!customer.IsActive)
        {
            return new RequestCustomerOtpResultDto(
                Sent: false,
                PhoneNumber: phone,
                ExpiresInSeconds: 0,
                RetryAfterSeconds: 0,
                Message: "حساب کاربری شما غیرفعال شده است. لطفاً با مدیریت کافه تماس بگیرید.");
        }

        var now = DateTimeOffset.UtcNow;
        var windowStart = now.AddMinutes(-SlidingWindowMinutes);

        var recentOtps = await dbContext.CustomerOtpCodes
            .Where(entry => entry.PhoneNumber == phone && entry.CreatedAtUtc >= windowStart)
            .OrderByDescending(entry => entry.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var latestActive = recentOtps.FirstOrDefault(entry => !entry.IsConsumed);
        if (latestActive is not null)
        {
            var elapsedSeconds = (int)Math.Floor((now - latestActive.CreatedAtUtc).TotalSeconds);
            if (elapsedSeconds < CustomerOtpCode.DefaultCooldownSeconds)
            {
                var retryAfter = Math.Max(1, CustomerOtpCode.DefaultCooldownSeconds - elapsedSeconds);
                var remainingExpiry = Math.Max(0, (int)Math.Ceiling((latestActive.ExpiresAtUtc - now).TotalSeconds));
                return new RequestCustomerOtpResultDto(
                    Sent: false,
                    PhoneNumber: phone,
                    ExpiresInSeconds: remainingExpiry,
                    RetryAfterSeconds: retryAfter,
                    Message: $"کد تایید به‌تازگی ارسال شده است. لطفاً {retryAfter} ثانیه دیگر دوباره تلاش کنید.",
                    IsRateLimited: true);
            }
        }

        if (recentOtps.Count >= MaxRequestsPerWindow)
        {
            var oldestInWindow = recentOtps[^1];
            var retryAfter = Math.Max(60, (int)Math.Ceiling((oldestInWindow.CreatedAtUtc.AddMinutes(SlidingWindowMinutes) - now).TotalSeconds));
            return new RequestCustomerOtpResultDto(
                Sent: false,
                PhoneNumber: phone,
                ExpiresInSeconds: 0,
                RetryAfterSeconds: retryAfter,
                Message: "تعداد درخواست‌های کد تایید بیش از حد مجاز است. لطفاً چند دقیقه دیگر دوباره تلاش کنید.",
                IsRateLimited: true);
        }

        // Invalidate any previous unconsumed OTPs for this phone number.
        foreach (var stale in recentOtps.Where(entry => !entry.IsConsumed))
        {
            stale.Invalidate(now);
        }

        var code = CustomerOtpCode.GenerateNumericCode(CustomerOtpCode.DefaultCodeLength);
        var otpEntity = new CustomerOtpCode(
            phone,
            code,
            now,
            CustomerOtpCode.DefaultExpirySeconds,
            CustomerOtpCode.DefaultMaxAttempts,
            request.RequestIp);

        dbContext.CustomerOtpCodes.Add(otpEntity);
        await dbContext.SaveChangesAsync(cancellationToken);

        var cafeName = await dbContext.SiteSettings
            .AsNoTracking()
            .Select(s => s.CafeName)
            .FirstOrDefaultAsync(cancellationToken);

        string? resolvedRecipientName = null;
        if (CustomerDirectoryService.IsMeaningfulCustomerName(request.PersianName, phone))
        {
            resolvedRecipientName = request.PersianName!.Trim();
        }
        else if (CustomerDirectoryService.IsMeaningfulCustomerName(customer.PersianName, phone))
        {
            resolvedRecipientName = customer.PersianName.Trim();
        }
        else
        {
            var contact = await dbContext.SmsContacts
                .AsNoTracking()
                .Where(c => c.Mobile == smsMobile)
                .Select(c => new { c.FirstName, c.LastName })
                .FirstOrDefaultAsync(cancellationToken);

            var contactName = contact is null
                ? null
                : string.Join(' ', new[] { contact.FirstName, contact.LastName }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();

            if (CustomerDirectoryService.IsMeaningfulCustomerName(contactName, phone))
            {
                resolvedRecipientName = contactName;
            }
        }

        if (!string.IsNullOrWhiteSpace(resolvedRecipientName))
        {
            // Avoid double honorifics like "عبادی عزیز عزیز" when template already appends "عزیز".
            resolvedRecipientName = resolvedRecipientName
                .Replace(" عزیز", "", StringComparison.Ordinal)
                .Replace(" گرامی", "", StringComparison.Ordinal)
                .Trim();
            if (!CustomerDirectoryService.IsMeaningfulCustomerName(resolvedRecipientName, phone))
            {
                resolvedRecipientName = null;
            }
        }

        var smsOutcome = await smsGateway.SendOtpAsync(
            phone,
            code,
            cafeName,
            resolvedRecipientName,
            cancellationToken);
        if (!smsOutcome.Success)
        {
            if (request.AllowDevBypass)
            {
                return new RequestCustomerOtpResultDto(
                    Sent: true,
                    PhoneNumber: phone,
                    ExpiresInSeconds: CustomerOtpCode.DefaultExpirySeconds,
                    RetryAfterSeconds: CustomerOtpCode.DefaultCooldownSeconds,
                    Message: $"[حالت لوکال] کد تایید شما: {code}",
                    DevOtpCode: code);
            }

            // Release cooldown if the SMS provider failed to send so the user can retry immediately.
            dbContext.CustomerOtpCodes.Remove(otpEntity);
            await dbContext.SaveChangesAsync(cancellationToken);

            return new RequestCustomerOtpResultDto(
                Sent: false,
                PhoneNumber: phone,
                ExpiresInSeconds: 0,
                RetryAfterSeconds: 0,
                Message: string.IsNullOrWhiteSpace(smsOutcome.Error)
                    ? "ارسال پیامک کد تایید ناموفق بود. لطفاً چند لحظه دیگر دوباره تلاش کنید."
                    : smsOutcome.Error);
        }

        return new RequestCustomerOtpResultDto(
            Sent: true,
            PhoneNumber: phone,
            ExpiresInSeconds: CustomerOtpCode.DefaultExpirySeconds,
            RetryAfterSeconds: CustomerOtpCode.DefaultCooldownSeconds,
            Message: request.AllowDevBypass
                ? $"[حالت لوکال] کد تایید شما: {code}"
                : "کد تایید ۶ رقمی به شماره موبایل شما ارسال شد.",
            DevOtpCode: request.AllowDevBypass ? code : null);
    }
}
