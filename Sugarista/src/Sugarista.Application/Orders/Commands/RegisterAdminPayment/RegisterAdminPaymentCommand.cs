using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Affiliates.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.DeliveryMethods.Services;
using Sugarista.Application.Inventory.Services;
using Sugarista.Application.Orders.Services;
using Sugarista.Application.Orders.Commands.UpdateAdminOrder;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Orders.Commands.RegisterAdminPayment;

/// <summary>
/// Finalizes an open invoice from the admin side: records the payment the cashier collected
/// (cash/card at the counter), marks the order paid and — in the same transaction —
/// deducts inventory (recipe lines + delivery packaging) and posts the accounting entry.
/// </summary>
public record RegisterAdminPaymentCommand(
    Guid OrderId,
    string PaymentMethod = "Cash",
    decimal? Amount = null,
    string? OrderKind = null,
    string? ComplimentaryReason = null) : IRequest<AdminOrderDetailDto>;

public class RegisterAdminPaymentCommandValidator : AbstractValidator<RegisterAdminPaymentCommand>
{
    public RegisterAdminPaymentCommandValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();

        RuleFor(command => command.PaymentMethod)
            .Must(method => string.IsNullOrWhiteSpace(method) ||
                            Enum.TryParse<PosPaymentMethod>(method, true, out _))
            .WithMessage("Payment method must be Cash, Card, CardToCard, Split, OnlineGateway, or Complimentary.");

        RuleFor(command => command.OrderKind)
            .Must(kind => string.IsNullOrWhiteSpace(kind) ||
                          Enum.TryParse<OrderKind>(kind, true, out _))
            .WithMessage("Order kind must be Standard, InternalUse, or Complimentary.");

        RuleFor(command => command.ComplimentaryReason).MaximumLength(300);
    }
}

public class RegisterAdminPaymentCommandHandler : IRequestHandler<RegisterAdminPaymentCommand, AdminOrderDetailDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IAccountingService _accountingService;
    private readonly ILoyaltyService _loyaltyService;
    private readonly ICurrentUserService? _currentUserService;
    private readonly IPrintJobService? _printJobService;
    private readonly IAffiliateCommissionLifecycleService? _affiliateLifecycleService;

    public RegisterAdminPaymentCommandHandler(
        IApplicationDbContext dbContext,
        IAccountingService accountingService,
        ILoyaltyService loyaltyService,
        ICurrentUserService? currentUserService = null,
        IPrintJobService? printJobService = null,
        IAffiliateCommissionLifecycleService? affiliateLifecycleService = null)
    {
        _dbContext = dbContext;
        _accountingService = accountingService;
        _loyaltyService = loyaltyService;
        _currentUserService = currentUserService;
        _printJobService = printJobService;
        _affiliateLifecycleService = affiliateLifecycleService;
    }

    public async Task<AdminOrderDetailDto> Handle(
        RegisterAdminPaymentCommand request,
        CancellationToken cancellationToken)
    {
        var order = await _dbContext.Orders
            .Include(o => o.Lines)
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken)
            ?? throw new KeyNotFoundException("Order was not found.");

        if (order.Status is OrderStatus.Paid or OrderStatus.Cancelled or OrderStatus.Failed)
        {
            throw new InvalidOperationException($"Invoice cannot be finalized in status '{order.Status}'.");
        }

        if (order.Status == OrderStatus.Held)
        {
            order.ResumeFromHold();
        }

        var parsedOrderKind = !string.IsNullOrWhiteSpace(request.OrderKind) &&
                              Enum.TryParse<OrderKind>(request.OrderKind, true, out var kind)
            ? kind
            : OrderKind.Standard;

        if (parsedOrderKind is OrderKind.InternalUse or OrderKind.Complimentary)
        {
            if (_currentUserService is not null &&
                !_currentUserService.HasPermission(AdminPermissions.Pos.ApplyManualDiscount) &&
                !_currentUserService.HasPermission(AdminPermissions.Accounting.Update))
            {
                throw new DomainException("شما مجوز ثبت سفارش رایگان یا مصرف داخلی را ندارید.");
            }

            order.CompleteWithoutCharge(parsedOrderKind, request.ComplimentaryReason);

            await OrderInventoryService.DeductInventoryForOrderLinesAsync(
                _dbContext,
                order,
                order.Lines.ToList(),
                cancellationToken);
            await DeliveryMethodInventoryService.DeductForOrderAsync(_dbContext, order, cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _accountingService.PostOrderPaymentAsync(order, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return AdminOrderMapper.ToDetail(order);
        }

        var remaining = order.TotalAmount - order.AmountPaid;
        if (remaining <= 0)
        {
            throw new InvalidOperationException("This invoice has no outstanding balance.");
        }

        var amount = request.Amount ?? remaining;
        if (amount <= 0 || amount > remaining)
        {
            throw new InvalidOperationException($"Payment amount must be between 0 and the outstanding {remaining:N0}.");
        }

        var parsedMethod = Enum.TryParse<PosPaymentMethod>(request.PaymentMethod, true, out var method)
            ? method
            : PosPaymentMethod.Cash;

        var payment = new OrderPayment(
            order.Id,
            payerKey: "admin",
            payerLabel: $"ثبت توسط صندوق‌دار ({Order.GetPaymentMethodLabel(parsedMethod)})",
            amount,
            paymentAuthority: $"ADMIN-{parsedMethod}-{Guid.NewGuid():N}",
            paymentMethod: parsedMethod);
        payment.MarkPaid(referenceId: $"manual-{parsedMethod}");
        _dbContext.OrderPayments.Add(payment);
        order.AddPayment(payment);

        order.RecordPartialPayment(amount);

        // Keep Order.PaymentMethod synced with recorded payment legs.
        var distinctMethods = order.Payments
            .Where(p => p.Status == OrderPaymentStatus.Paid && p.PaymentMethod.HasValue)
            .Select(p => p.PaymentMethod!.Value)
            .Distinct()
            .ToList();
        if (distinctMethods.Count == 1)
        {
            order.SetPaymentMethod(distinctMethods[0]);
        }
        else if (distinctMethods.Count > 1)
        {
            order.SetPaymentMethod(PosPaymentMethod.Split);
        }

        // Financial + inventory events, together and immediately:
        await OrderInventoryService.DeductInventoryForOrderLinesAsync(
            _dbContext,
            order,
            order.Lines.ToList(),
            cancellationToken);
        await DeliveryMethodInventoryService.DeductForOrderAsync(_dbContext, order, cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (order.Status == OrderStatus.Paid)
        {
            await _accountingService.PostOrderPaymentAsync(order, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            if (_printJobService is not null)
            {
                await _printJobService.EnqueueOrderReceiptsAsync(order, cancellationToken);
            }

            await _loyaltyService.AwardForPaidOrderAsync(order, cancellationToken);

            if (_affiliateLifecycleService is not null)
            {
                await _affiliateLifecycleService.SyncForOrderAsync(order, cancellationToken: cancellationToken);
            }
        }

        return AdminOrderMapper.ToDetail(order);
    }
}
