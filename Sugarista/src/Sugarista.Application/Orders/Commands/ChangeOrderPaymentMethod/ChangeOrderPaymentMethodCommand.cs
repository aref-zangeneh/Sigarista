using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Orders.Commands.UpdateAdminOrder;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Orders.Commands.ChangeOrderPaymentMethod;

public record PaymentMethodAllocationInput(
    PosPaymentMethod Method,
    decimal Amount,
    string? Reference = null);

public record ChangeOrderPaymentMethodCommand(
    Guid OrderId,
    PosPaymentMethod PaymentMethod,
    string? Reference = null,
    string? Reason = null,
    IReadOnlyList<PaymentMethodAllocationInput>? PaymentAllocations = null) : IRequest<AdminOrderDetailDto>;

public class ChangeOrderPaymentMethodCommandValidator : AbstractValidator<ChangeOrderPaymentMethodCommand>
{
    public ChangeOrderPaymentMethodCommandValidator()
    {
        RuleFor(c => c.OrderId).NotEmpty();
        RuleFor(c => c.Reference).MaximumLength(120);
        RuleFor(c => c.Reason).MaximumLength(300);
    }
}

public class ChangeOrderPaymentMethodCommandHandler
    : IRequestHandler<ChangeOrderPaymentMethodCommand, AdminOrderDetailDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IAccountingService _accountingService;
    private readonly ICurrentUserService? _currentUserService;

    public ChangeOrderPaymentMethodCommandHandler(
        IApplicationDbContext dbContext,
        IAccountingService accountingService,
        ICurrentUserService? currentUserService = null)
    {
        _dbContext = dbContext;
        _accountingService = accountingService;
        _currentUserService = currentUserService;
    }

    public async Task<AdminOrderDetailDto> Handle(
        ChangeOrderPaymentMethodCommand request,
        CancellationToken cancellationToken)
    {
        // Defense-in-depth RBAC check (controller also enforces [RequirePermission])
        if (_currentUserService is not null &&
            !_currentUserService.HasPermission(AdminPermissions.Orders.ChangePaymentMethod))
        {
            throw new DomainException("شما مجوز تغییر نحوه پرداخت سفارش‌های تسویه‌شده را ندارید.");
        }

        var order = await _dbContext.Orders
            .Include(o => o.Lines)
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken)
            ?? throw new KeyNotFoundException("سفارش مورد نظر پیدا نشد.");

        if (order.Status != OrderStatus.Paid)
        {
            throw new DomainException("تغییر نحوه پرداخت فقط برای سفارش‌های تسویه‌شده مجاز است.");
        }

        if (order.IsNonRevenue || order.OrderKind != OrderKind.Standard)
        {
            throw new DomainException("سفارش‌های رایگان یا مصرف داخلی قابلیت تغییر نحوه پرداخت ندارند.");
        }

        // Guard: protect wallet ledger integrity — orders paid via wallet cannot be directly reclassified
        var hasWalletPayment = order.PaymentMethod == PosPaymentMethod.Wallet
            || order.Payments.Any(p => p.Status == OrderPaymentStatus.Paid && p.PaymentMethod == PosPaymentMethod.Wallet);

        if (!hasWalletPayment)
        {
            hasWalletPayment = await _dbContext.WalletTransactions
                .AsNoTracking()
                .AnyAsync(t => t.OrderId == order.Id && t.Amount < 0m, cancellationToken);
        }

        if (hasWalletPayment)
        {
            throw new DomainException(
                "سفارش‌هایی که تمام یا بخشی از آن‌ها با کیف پول تسویه شده است، جهت حفظ صحت موجودی کیف پول قابل تغییر مستقیم روش پرداخت نیستند.");
        }

        if (request.PaymentMethod == PosPaymentMethod.Wallet
            || (request.PaymentAllocations?.Any(a => a.Method == PosPaymentMethod.Wallet) ?? false))
        {
            throw new DomainException("تغییر نحوه پرداخت به کیف پول برای سفارش‌های تسویه‌شده مجاز نیست.");
        }

        var oldMethodLabel = BuildCurrentMethodSummary(order);

        // Build target allocations
        List<(PosPaymentMethod Method, decimal Amount, string? Reference)> targetAllocations;
        if (request.PaymentAllocations is { Count: > 0 })
        {
            targetAllocations = request.PaymentAllocations
                .Where(a => a.Amount > 0m)
                .Select(a => (a.Method, Math.Round(a.Amount, 2, MidpointRounding.AwayFromZero), a.Reference))
                .ToList();
        }
        else if (request.PaymentMethod == PosPaymentMethod.Split)
        {
            throw new DomainException("برای پرداخت ترکیبی باید حداقل دو بخش پرداخت با مجموع برابر مبلغ سفارش مشخص شود.");
        }
        else
        {
            targetAllocations =
            [
                (request.PaymentMethod, Math.Round(order.TotalAmount, 2, MidpointRounding.AwayFromZero), request.Reference)
            ];
        }

        // Domain validation & payment method update (leaves PaidAt, Status, InventoryDeducted, TotalAmount untouched)
        var newPayments = order.ReplacePaidPaymentMethod(targetAllocations);

        // Replace OrderPayments rows cleanly in DB
        var oldPayments = order.Payments.ToList();
        foreach (var oldPayment in oldPayments)
        {
            order.Payments.Remove(oldPayment);
            _dbContext.OrderPayments.Remove(oldPayment);
        }

        foreach (var newPayment in newPayments)
        {
            order.Payments.Add(newPayment);
            _dbContext.OrderPayments.Add(newPayment);
        }

        // Surgically reclassify Cash/Bank debit lines on the existing accounting journal entry (if any)
        if (!order.IsExcludedFromAccounting)
        {
            await _accountingService.UpdateOrderPaymentMethodAccountingAsync(order, cancellationToken);
        }

        // Explicit audit log record
        var newMethodLabel = BuildCurrentMethodSummary(order);
        var reasonText = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var description = $"تغییر نحوه پرداخت سفارش #{order.TrackingCode} از «{oldMethodLabel}» به «{newMethodLabel}»"
            + (reasonText is not null ? $" — علت: {reasonText}" : string.Empty);

        Guid? actorGuid = Guid.TryParse(_currentUserService?.UserId, out var parsedActorId)
            ? parsedActorId
            : null;
        string actorUsername = _currentUserService?.UserId ?? "system";
        string? actorDisplayName = null;
        if (actorGuid.HasValue)
        {
            var actor = await _dbContext.AdminUsers
                .AsNoTracking()
                .Where(u => u.Id == actorGuid.Value)
                .Select(u => new { u.Username, u.DisplayName })
                .FirstOrDefaultAsync(cancellationToken);
            if (actor is not null)
            {
                actorUsername = actor.Username;
                actorDisplayName = actor.DisplayName;
            }
        }

        _dbContext.AdminActivityLogs.Add(new AdminActivityLog(
            actorId: actorGuid,
            actorUsername: actorUsername,
            actorDisplayName: actorDisplayName,
            action: "order.change-payment-method",
            sectionId: "orders",
            sectionTitle: "سفارش‌ها",
            entityLabel: $"سفارش #{order.TrackingCode}",
            description: description,
            changedFields: ["PaymentMethod", "OrderPayments", "JournalLines"],
            httpMethod: "PATCH",
            path: $"/api/admin/orders/{order.Id}/payment-method",
            statusCode: 200,
            succeeded: true,
            ipAddress: null,
            userAgent: null,
            occurredAt: DateTimeOffset.UtcNow));

        await _dbContext.SaveChangesAsync(cancellationToken);
        return AdminOrderMapper.ToDetail(order);
    }

    private static string BuildCurrentMethodSummary(Order order)
    {
        var paidLegs = order.Payments
            .Where(p => p.Status == OrderPaymentStatus.Paid && p.PaymentMethod != null && p.Amount > 0m)
            .ToList();

        if (paidLegs.Count > 1 || (order.PaymentMethod == PosPaymentMethod.Split && paidLegs.Count > 0))
        {
            var parts = paidLegs
                .GroupBy(p => p.PaymentMethod!.Value)
                .Select(g => $"{Order.GetPaymentMethodLabel(g.Key)} ({g.Sum(x => x.Amount):N0})");
            return $"پرداخت ترکیبی ({string.Join(" + ", parts)})";
        }

        var method = paidLegs.FirstOrDefault()?.PaymentMethod ?? order.PaymentMethod;
        if (!method.HasValue)
        {
            return "نامشخص";
        }

        var label = Order.GetPaymentMethodLabel(method.Value);
        var reference = paidLegs.FirstOrDefault()?.ReferenceId;
        return !string.IsNullOrWhiteSpace(reference) ? $"{label} (پیگیری: {reference})" : label;
    }
}
