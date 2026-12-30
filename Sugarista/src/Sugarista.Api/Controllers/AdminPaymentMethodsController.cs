using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Payments;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Full management of Payment Methods, Saman Electronic Payment (SEP) dynamic options,
/// dedicated Sandbox gateway, online payment transaction ledger, and 50-minute SEP Reverse.
/// </summary>
[Authorize]
[ApiController]
[Route("api/admin/payment-methods")]
public sealed class AdminPaymentMethodsController : ControllerBase
{
    public const string DefaultCallbackUrl = "https://sugarista.ir/api/payments/callback";
    public const int DefaultCallbackPort = 443;
    public const string DefaultServerIp = "193.176.242.144";

    private readonly IApplicationDbContext _dbContext;
    private readonly IPaymentGateway _paymentGateway;
    private readonly ISepPaymentService _sepPaymentService;
    private readonly ISecretProtector _secretProtector;

    public AdminPaymentMethodsController(
        IApplicationDbContext dbContext,
        IPaymentGateway paymentGateway,
        ISepPaymentService sepPaymentService,
        ISecretProtector secretProtector)
    {
        _dbContext = dbContext;
        _paymentGateway = paymentGateway;
        _sepPaymentService = sepPaymentService;
        _secretProtector = secretProtector;
    }

    [HttpGet]
    [RequirePermission(AdminPermissions.SiteSettings.View)]
    public async Task<IActionResult> List(CancellationToken ct = default)
    {
        await EnsureBuiltInSandboxExistsAsync(ct);

        var items = await _dbContext.PaymentGatewayConfigs
            .AsNoTracking()
            .OrderByDescending(g => g.IsDefault)
            .ThenBy(g => g.IsSandbox)
            .ThenBy(g => g.DisplayOrder)
            .ThenBy(g => g.Title)
            .ToListAsync(ct);

        var txStats = await _dbContext.PaymentTransactions
            .AsNoTracking()
            .GroupBy(t => t.Status)
            .Select(g => new { status = g.Key, count = g.Count(), totalToman = g.Sum(x => x.AmountToman) })
            .ToListAsync(ct);

        var scheme = Request.IsHttps ? "https" : Request.Scheme;
        var host = Request.Host.Value;
        var detectedCallbackUrl = !string.IsNullOrWhiteSpace(host) &&
                                  !host.Contains("localhost", StringComparison.OrdinalIgnoreCase) &&
                                  !host.StartsWith("127.", StringComparison.Ordinal)
            ? $"{scheme}://{host}/api/payments/callback"
            : DefaultCallbackUrl;

        return Ok(new
        {
            callbackInfo = new
            {
                callbackUrl = detectedCallbackUrl,
                productionCallbackUrl = DefaultCallbackUrl,
                callbackPort = DefaultCallbackPort,
                serverIp = DefaultServerIp,
                protocol = "HTTPS (GET & POST)",
            },
            stats = new
            {
                verifiedCount = txStats.Where(s => s.status == PaymentTransactionStatus.Verified).Sum(s => s.count),
                verifiedAmountToman = txStats.Where(s => s.status == PaymentTransactionStatus.Verified).Sum(s => s.totalToman),
                failedCount = txStats.Where(s => s.status is PaymentTransactionStatus.Failed or PaymentTransactionStatus.Cancelled).Sum(s => s.count),
                reversedCount = txStats.Where(s => s.status is PaymentTransactionStatus.Reversed or PaymentTransactionStatus.AmountMismatchReversed).Sum(s => s.count),
                doubleSpendBlockedCount = txStats.Where(s => s.status == PaymentTransactionStatus.DoubleSpendBlocked).Sum(s => s.count),
            },
            items = items.Select(MapDto),
        });
    }

    [HttpPost]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> Create([FromBody] UpsertPaymentMethodDto request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return BadRequest(new { message = "عنوان روش پرداخت / درگاه الزامی است." });
        }

        string? settingsJson = null;
        if (request.ProviderType == PaymentGatewayProviderType.Saman)
        {
            var sep = (request.SepSettings ?? new SepGatewayOptions()).Normalize();
            if (request.IsEnabled)
            {
                var errors = sep.Validate(request.MerchantId, request.CallbackUrl ?? DefaultCallbackUrl);
                if (errors.Count > 0)
                {
                    return BadRequest(new { message = errors[0], errors });
                }
            }
            settingsJson = sep.Serialize();
        }

        var key = string.IsNullOrWhiteSpace(request.Key)
            ? $"{request.ProviderType.ToString().ToLowerInvariant()}-{Guid.NewGuid().ToString("N")[..6]}"
            : request.Key.Trim().ToLowerInvariant();

        if (await _dbContext.PaymentGatewayConfigs.AnyAsync(g => g.Key == key, ct))
        {
            return Conflict(new { message = "کلید این درگاه تکراری است." });
        }

        if (request.IsDefault)
        {
            await ClearOtherDefaultsAsync(null, ct);
        }

        var entity = PaymentGatewayConfig.Create(
            key: key,
            title: request.Title,
            providerType: request.ProviderType,
            isEnabled: request.IsEnabled,
            isDefault: request.IsDefault,
            isSandbox: request.IsSandbox,
            merchantId: request.MerchantId,
            terminalPassword: _secretProtector.Protect(request.TerminalPassword),
            callbackUrl: request.CallbackUrl,
            sandboxDefaultOutcome: request.SandboxDefaultOutcome,
            sandboxDelayMs: request.SandboxDelayMs,
            description: request.Description,
            displayOrder: request.DisplayOrder,
            settingsJson: settingsJson);

        _dbContext.PaymentGatewayConfigs.Add(entity);
        await _dbContext.SaveChangesAsync(ct);

        return Ok(MapDto(entity));
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpsertPaymentMethodDto request, CancellationToken ct = default)
    {
        var entity = await _dbContext.PaymentGatewayConfigs.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (entity is null) return NotFound(new { message = "روش پرداخت یافت نشد." });

        var effectiveProvider = entity.Key == "sandbox" ? PaymentGatewayProviderType.Sandbox : request.ProviderType;

        string? settingsJson = null;
        if (effectiveProvider == PaymentGatewayProviderType.Saman)
        {
            var sep = (request.SepSettings ?? SepGatewayOptions.Parse(entity.SettingsJson)).Normalize();
            if (request.IsEnabled)
            {
                var errors = sep.Validate(request.MerchantId, request.CallbackUrl ?? entity.CallbackUrl);
                if (errors.Count > 0)
                {
                    return BadRequest(new { message = errors[0], errors });
                }
            }
            settingsJson = sep.Serialize();
        }

        if (request.IsDefault)
        {
            await ClearOtherDefaultsAsync(id, ct);
        }

        entity.Update(
            title: request.Title,
            providerType: effectiveProvider,
            isEnabled: request.IsEnabled,
            isDefault: request.IsDefault,
            isSandbox: entity.Key == "sandbox" || request.IsSandbox,
            merchantId: request.MerchantId,
            terminalPassword: _secretProtector.Protect(request.TerminalPassword),
            callbackUrl: request.CallbackUrl,
            sandboxDefaultOutcome: request.SandboxDefaultOutcome,
            sandboxDelayMs: request.SandboxDelayMs,
            description: request.Description,
            displayOrder: request.DisplayOrder,
            settingsJson: settingsJson);

        await _dbContext.SaveChangesAsync(ct);
        return Ok(MapDto(entity));
    }

    [HttpPost("{id:guid}/toggle")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> Toggle(Guid id, [FromBody] TogglePaymentMethodDto request, CancellationToken ct = default)
    {
        var entity = await _dbContext.PaymentGatewayConfigs.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (entity is null) return NotFound(new { message = "روش پرداخت یافت نشد." });

        if (request.IsEnabled && entity.ProviderType == PaymentGatewayProviderType.Saman)
        {
            var sep = SepGatewayOptions.Parse(entity.SettingsJson);
            var errors = sep.Validate(entity.MerchantId, entity.CallbackUrl);
            if (errors.Count > 0)
            {
                return BadRequest(new { message = $"پیش از فعال‌سازی درگاه سامان این مورد را تکمیل کنید: {errors[0]}", errors });
            }
        }

        entity.SetEnabled(request.IsEnabled);
        if (!request.IsEnabled && entity.IsDefault)
        {
            entity.SetDefault(false);
        }

        await _dbContext.SaveChangesAsync(ct);
        return Ok(MapDto(entity));
    }

    [HttpPost("{id:guid}/set-default")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> SetDefault(Guid id, CancellationToken ct = default)
    {
        var entity = await _dbContext.PaymentGatewayConfigs.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (entity is null) return NotFound(new { message = "روش پرداخت یافت نشد." });

        if (!entity.IsEnabled)
        {
            return BadRequest(new { message = "ابتدا درگاه را فعال کنید، سپس آن را به عنوان پیش‌فرض انتخاب نمایید." });
        }

        await ClearOtherDefaultsAsync(id, ct);
        entity.SetDefault(true);
        await _dbContext.SaveChangesAsync(ct);
        return Ok(MapDto(entity));
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct = default)
    {
        var entity = await _dbContext.PaymentGatewayConfigs.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (entity is null) return NotFound();

        if (string.Equals(entity.Key, "sandbox", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = "درگاه سندباکس اختصاصی قابل حذف نیست؛ می‌توانید آن را غیرفعال کنید." });
        }

        _dbContext.PaymentGatewayConfigs.Remove(entity);
        await _dbContext.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Computes an irreversible MD5 hash of a 16-digit card number for SEP's HashedCardNumber restriction.
    /// Per SEP PDF v3.6 page 24, raw card numbers are NEVER persisted or logged.
    /// </summary>
    [HttpPost("hash-card")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public IActionResult HashCardNumber([FromBody] HashCardNumberRequestDto request)
    {
        try
        {
            var (md5Hash, maskedPan) = SepGatewayOptions.HashCardNumberMd5(request.CardNumber ?? string.Empty);
            return Ok(new { hash = md5Hash, maskedPan });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Validates Saman SEP configuration (TerminalId, IBANs, PurchaseIds, CallbackUrl) and tests HTTPS reachability to sep.shaparak.ir.
    /// </summary>
    [HttpPost("{id:guid}/test-sep")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> TestSepGateway(Guid id, CancellationToken ct = default)
    {
        var entity = await _dbContext.PaymentGatewayConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id, ct);
        if (entity is null) return NotFound(new { message = "درگاه پرداخت یافت نشد." });
        if (entity.ProviderType != PaymentGatewayProviderType.Saman)
        {
            return BadRequest(new { message = "این تست مخصوص درگاه پرداخت الکترونیک سامان (سپ) است." });
        }

        var result = await _sepPaymentService.TestGatewayAsync(entity, ct);
        return Ok(result);
    }

    [HttpGet("transactions")]
    [RequirePermission(AdminPermissions.SiteSettings.View)]
    public async Task<IActionResult> ListTransactions(
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 5, 100);

        var query = _dbContext.PaymentTransactions.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status) &&
            Enum.TryParse<PaymentTransactionStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(t => t.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(t =>
                t.ResNum.ToLower().Contains(term) ||
                (t.RefNum != null && t.RefNum.ToLower().Contains(term)) ||
                (t.Rrn != null && t.Rrn.ToLower().Contains(term)) ||
                (t.TraceNo != null && t.TraceNo.ToLower().Contains(term)) ||
                (t.TrackingCode != null && t.TrackingCode.ToLower().Contains(term)) ||
                (t.MaskedPan != null && t.MaskedPan.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var now = DateTimeOffset.UtcNow;

        return Ok(new
        {
            page,
            pageSize,
            totalCount,
            totalPages = (int)Math.Ceiling(totalCount / (double)pageSize),
            items = rows.Select(t =>
            {
                var verifiedRefTime = t.VerifiedAt ?? t.CreatedAt;
                var remainingReverseMin = t.Status == PaymentTransactionStatus.Verified
                    ? Math.Max(0, (int)Math.Floor(50 - (now - verifiedRefTime).TotalMinutes))
                    : 0;
                return new
                {
                    id = t.Id,
                    orderId = t.OrderId,
                    trackingCode = t.TrackingCode,
                    providerType = t.ProviderType.ToString(),
                    resNum = t.ResNum,
                    refNum = t.RefNum,
                    rrn = t.Rrn,
                    traceNo = t.TraceNo,
                    maskedPan = t.MaskedPan,
                    terminalNumber = t.TerminalNumber,
                    amountToman = t.AmountToman,
                    amountRials = t.AmountRials,
                    wageRials = t.WageRials,
                    verifiedAmountRials = t.VerifiedAmountRials,
                    affectiveAmountRials = t.AffectiveAmountRials,
                    status = t.Status.ToString(),
                    state = t.State,
                    stateCode = t.StateCode,
                    verifyResultCode = t.VerifyResultCode,
                    verifyResultDescription = t.VerifyResultDescription,
                    errorMessage = t.ErrorMessage,
                    canReverse = t.Status == PaymentTransactionStatus.Verified && remainingReverseMin > 0 && !string.IsNullOrWhiteSpace(t.RefNum),
                    reverseRemainingMinutes = remainingReverseMin,
                    createdAt = t.CreatedAt,
                    verifiedAt = t.VerifiedAt,
                    reversedAt = t.ReversedAt,
                    reverseResultCode = t.ReverseResultCode,
                    reverseResultDescription = t.ReverseResultDescription,
                };
            }),
        });
    }

    /// <summary>
    /// Reverses a verified SEP transaction within the official 50-minute bank window (PDF v3.6 page 18).
    /// </summary>
    [HttpPost("transactions/{txId:guid}/reverse")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> ReverseTransaction(Guid txId, CancellationToken ct = default)
    {
        var result = await _sepPaymentService.ReverseTransactionAsync(txId, ct);
        if (!result.IsSuccessful)
        {
            return BadRequest(new { message = result.Message, resultCode = result.ResultCode });
        }
        return Ok(result);
    }

    /// <summary>
    /// Runs an isolated end-to-end self-test of the Sandbox gateway (Request → Callback URL → Verify)
    /// without creating any fake order in the production database.
    /// </summary>
    [HttpPost("sandbox/test-transaction")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> RunSandboxSelfTest([FromBody] SandboxTestRequestDto? request, CancellationToken ct = default)
    {
        await EnsureBuiltInSandboxExistsAsync(ct);
        var sandbox = await _dbContext.PaymentGatewayConfigs
            .AsNoTracking()
            .FirstAsync(g => g.Key == "sandbox", ct);

        if (!sandbox.IsEnabled)
        {
            return BadRequest(new { message = "درگاه سندباکس غیرفعال است. ابتدا آن را فعال کنید و دوباره تست بگیرید." });
        }

        var testAmount = request?.Amount is > 0 ? request.Amount.Value : 10_000m;
        var testOrderId = Guid.NewGuid();
        var reqResult = await _paymentGateway.RequestPaymentAsync(
            testOrderId,
            testAmount,
            sandbox.CallbackUrl,
            "تست سلامت درگاه سندباکس شوگریستا",
            ct);

        if (sandbox.SandboxDelayMs > 0)
        {
            await Task.Delay(Math.Min(sandbox.SandboxDelayMs, 2000), ct);
        }

        var outcome = request?.ForceOutcome ?? sandbox.SandboxDefaultOutcome;
        if (outcome is SandboxPaymentOutcome.Failed or SandboxPaymentOutcome.Cancelled)
        {
            return Ok(new
            {
                success = false,
                status = outcome == SandboxPaymentOutcome.Cancelled ? "CANCELLED" : "FAILED",
                authority = reqResult.Authority,
                redirectUrl = reqResult.RedirectUrl,
                referenceId = (string?)null,
                amount = testAmount,
                callbackUrl = sandbox.CallbackUrl,
                message = outcome == SandboxPaymentOutcome.Cancelled
                    ? "شبیه‌سازی انصراف کاربر از پرداخت با موفقیت انجام شد."
                    : "شبیه‌سازی خطای بانکی با موفقیت انجام شد.",
            });
        }

        var verify = await _paymentGateway.VerifyPaymentAsync(reqResult.Authority, testAmount, ct);
        return Ok(new
        {
            success = verify.IsSuccessful,
            status = verify.IsSuccessful ? "VERIFIED" : "FAILED",
            authority = reqResult.Authority,
            redirectUrl = reqResult.RedirectUrl,
            referenceId = verify.ReferenceId,
            amount = testAmount,
            callbackUrl = sandbox.CallbackUrl,
            message = verify.IsSuccessful
                ? $"تراکنش تستی سندباکس با موفقیت تأیید شد (کد رهگیری: {verify.ReferenceId})."
                : verify.Message,
        });
    }

    private async Task EnsureBuiltInSandboxExistsAsync(CancellationToken ct)
    {
        if (await _dbContext.PaymentGatewayConfigs.AnyAsync(g => g.Key == "sandbox", ct))
        {
            return;
        }

        _dbContext.PaymentGatewayConfigs.Add(PaymentGatewayConfig.CreateBuiltInSandbox());
        await _dbContext.SaveChangesAsync(ct);
    }

    private async Task ClearOtherDefaultsAsync(Guid? exceptId, CancellationToken ct)
    {
        var currentDefaults = await _dbContext.PaymentGatewayConfigs
            .Where(g => g.IsDefault && (!exceptId.HasValue || g.Id != exceptId.Value))
            .ToListAsync(ct);

        foreach (var g in currentDefaults)
        {
            g.SetDefault(false);
        }
    }

    private static object MapDto(PaymentGatewayConfig g) => new
    {
        id = g.Id,
        key = g.Key,
        title = g.Title,
        providerType = g.ProviderType.ToString(),
        providerTypeValue = (int)g.ProviderType,
        isEnabled = g.IsEnabled,
        isDefault = g.IsDefault,
        isSandbox = g.IsSandbox,
        isBuiltIn = string.Equals(g.Key, "sandbox", StringComparison.OrdinalIgnoreCase),
        merchantId = g.MerchantId,
        hasTerminalPassword = !string.IsNullOrWhiteSpace(g.TerminalPassword),
        callbackUrl = g.CallbackUrl,
        sandboxDefaultOutcome = g.SandboxDefaultOutcome.ToString(),
        sandboxDefaultOutcomeValue = (int)g.SandboxDefaultOutcome,
        sandboxDelayMs = g.SandboxDelayMs,
        description = g.Description,
        displayOrder = g.DisplayOrder,
        sepSettings = g.ProviderType == PaymentGatewayProviderType.Saman
            ? SepGatewayOptions.Parse(g.SettingsJson)
            : null,
        updatedAt = g.LastModifiedAt ?? g.CreatedAt,
    };
}

public sealed record UpsertPaymentMethodDto(
    string? Key,
    string Title,
    PaymentGatewayProviderType ProviderType,
    bool IsEnabled,
    bool IsDefault,
    bool IsSandbox,
    string? MerchantId,
    string? TerminalPassword,
    string? CallbackUrl,
    SandboxPaymentOutcome SandboxDefaultOutcome = SandboxPaymentOutcome.AskUser,
    int SandboxDelayMs = 400,
    string? Description = null,
    int DisplayOrder = 0,
    SepGatewayOptions? SepSettings = null);

public sealed record TogglePaymentMethodDto(bool IsEnabled);

public sealed record HashCardNumberRequestDto(string? CardNumber);

public sealed record SandboxTestRequestDto(
    decimal? Amount = null,
    SandboxPaymentOutcome? ForceOutcome = null);
