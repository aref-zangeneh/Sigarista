using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Affiliates.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Orders.Commands.UpdateAdminOrder;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Orders.Commands.UpdateOrderFulfillment;

public record UpdateOrderFulfillmentCommand(
    Guid OrderId,
    FulfillmentStatus FulfillmentStatus,
    bool SendSms = false,
    int? EstimatedMinutes = null)
    : IRequest<AdminOrderDetailDto>;

public class UpdateOrderFulfillmentCommandValidator : AbstractValidator<UpdateOrderFulfillmentCommand>
{
    public UpdateOrderFulfillmentCommandValidator()
    {
        RuleFor(c => c.OrderId).NotEmpty();
        RuleFor(c => c.FulfillmentStatus)
            .Must(status => status is FulfillmentStatus.Registered
                or FulfillmentStatus.Preparing
                or FulfillmentStatus.Ready
                or FulfillmentStatus.OutForDelivery
                or FulfillmentStatus.Completed)
            .WithMessage("Invalid fulfillment status.");
    }
}

public class UpdateOrderFulfillmentCommandHandler : IRequestHandler<UpdateOrderFulfillmentCommand, AdminOrderDetailDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ISmsService _smsService;
    private readonly ILogger<UpdateOrderFulfillmentCommandHandler> _logger;
    private readonly IAffiliateCommissionLifecycleService? _affiliateLifecycleService;

    public UpdateOrderFulfillmentCommandHandler(
        IApplicationDbContext dbContext,
        ISmsService smsService,
        ILogger<UpdateOrderFulfillmentCommandHandler> logger,
        IAffiliateCommissionLifecycleService? affiliateLifecycleService = null)
    {
        _dbContext = dbContext;
        _smsService = smsService;
        _logger = logger;
        _affiliateLifecycleService = affiliateLifecycleService;
    }

    public async Task<AdminOrderDetailDto> Handle(
        UpdateOrderFulfillmentCommand request,
        CancellationToken cancellationToken)
    {
        var order = await _dbContext.Orders
            .Include(o => o.Lines)
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken)
            ?? throw new KeyNotFoundException("Order was not found.");

        if (order.Status != OrderStatus.Paid)
        {
            throw new Sugarista.Domain.Exceptions.DomainException(
                "فقط سفارش‌های پرداخت‌شده را می‌توان در صف آماده‌سازی تغییر وضعیت داد.");
        }

        // Idempotent: if already in the requested state, do not fail on duplicate clicks
        if (order.FulfillmentStatus != request.FulfillmentStatus)
        {
            order.UpdateFulfillment(request.FulfillmentStatus);
        }

        var hasRealPhone = !string.IsNullOrWhiteSpace(order.CustomerPhone) &&
                           !string.Equals(order.CustomerPhone.Trim(), "POS", StringComparison.OrdinalIgnoreCase);

        if (request.FulfillmentStatus == FulfillmentStatus.Preparing &&
            request.EstimatedMinutes is > 0 &&
            request.SendSms &&
            hasRealPhone)
        {
            try
            {
                await _smsService.SendOrderPreparingAsync(
                    order.CustomerPhone,
                    order.TrackingCode,
                    order.CustomerName,
                    request.EstimatedMinutes.Value,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send preparing ETA SMS for order {OrderId}", order.Id);
            }
        }

        if (request.FulfillmentStatus == FulfillmentStatus.Ready)
        {
            if (request.SendSms && order.ReadySmsSentAt is null && hasRealPhone)
            {
                try
                {
                    await _smsService.SendOrderReadyAsync(
                        order.CustomerPhone,
                        order.TrackingCode,
                        order.CustomerName,
                        cancellationToken);
                    order.MarkReadySmsSent();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to send ready SMS for order {OrderId}", order.Id);
                }
            }

            // POS orders complete in 2 steps (شروع آماده‌سازی -> آماده شد) with no separate "تحویل داده شد" click needed.
            if (order.Channel == OrderChannel.Pos)
            {
                order.UpdateFulfillment(FulfillmentStatus.Completed);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (_affiliateLifecycleService is not null)
        {
            await _affiliateLifecycleService.SyncForOrderAsync(order, cancellationToken: cancellationToken);
        }

        return AdminOrderMapper.ToDetail(order);
    }
}
