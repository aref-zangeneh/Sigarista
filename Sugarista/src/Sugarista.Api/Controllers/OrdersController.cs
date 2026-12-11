using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Sugarista.Application.Orders.Commands.ConfirmMockPayment;
using Sugarista.Application.Orders.Commands.ConfirmSplitMockPayment;
using Sugarista.Application.Orders.Commands.CreateOrderCheckout;
using Sugarista.Application.Orders.Commands.InitiateSplitPayment;
using Sugarista.Application.Orders.Queries.GetOrderByTrackingCode;
using Sugarista.Application.Orders.Queries.GetSplitOrderStatus;
using Sugarista.Application.Pickup;
using Sugarista.Application.Pickup.Commands;
using Sugarista.Application.Pickup.Commands.CancelCustomerOrder;
using Sugarista.Application.Pickup.Commands.RescheduleCustomerOrder;
using Sugarista.Application.Pickup.Queries.GetPickupSlots;

using Sugarista.Application.Common.MultiTenancy;

namespace Sugarista.Api.Controllers;

[Route("api/orders")]
[EnableRateLimiting("checkout")]
public class OrdersController : ApiControllerBase
{
    [HttpPost("checkout")]
    public async Task<ActionResult<CreateOrderCheckoutResultDto>> Checkout(
        [FromBody] CreateOrderCheckoutCommand command,
        [FromServices] ITenantQuotaService quotaService,
        CancellationToken cancellationToken)
    {
        var quotaDecision = await quotaService.EvaluateOrderCreationAsync(
            OrderQuotaChannel.OnlineMenu,
            cancellationToken);

        if (!quotaDecision.Allowed)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new
            {
                code = quotaDecision.BlockCode,
                message = quotaDecision.MessageFa,
                usedOrders = quotaDecision.UsedOrders,
                maxOrders = quotaDecision.MaxOrders,
            });
        }

        Guid? affiliateTrackingToken = null;
        if (Request.Cookies.TryGetValue(AffiliateRedirectController.AffiliateCookieName, out var rawToken) &&
            Guid.TryParse(rawToken, out var parsedToken))
        {
            affiliateTrackingToken = parsedToken;
        }

        var enriched = command with
        {
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            AffiliateTrackingToken = command.AffiliateTrackingToken ?? affiliateTrackingToken,
        };

        var result = await Mediator.Send(enriched, cancellationToken);
        await quotaService.RecordOrderCreatedAsync(quotaDecision.IsSoftBlockGrace, cancellationToken);
        return Ok(result);
    }

    [HttpGet("pickup-slots")]
    public async Task<ActionResult<PickupScheduleDto>> GetPickupSlots(
        [FromQuery] int? daysAhead = null,
        CancellationToken cancellationToken = default)
    {
        return Ok(await Mediator.Send(new GetPickupSlotsQuery(daysAhead), cancellationToken));
    }

    [HttpPost("{id:guid}/confirm-mock")]
    public async Task<ActionResult<ConfirmMockPaymentResultDto>> ConfirmMockPayment(
        Guid id,
        [FromBody] ConfirmMockPaymentRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(
            new ConfirmMockPaymentCommand(id, request.Authority),
            cancellationToken));
    }

    [HttpGet("{id:guid}/split-status")]
    public async Task<ActionResult<SplitOrderStatusDto>> GetSplitStatus(
        Guid id,
        CancellationToken cancellationToken)
    {
        var order = await Mediator.Send(new GetSplitOrderStatusQuery(id), cancellationToken);
        if (order is null)
        {
            return NotFound();
        }

        return Ok(order);
    }

    [HttpPost("{id:guid}/split-payment")]
    public async Task<ActionResult<InitiateSplitPaymentResultDto>> InitiateSplitPayment(
        Guid id,
        [FromBody] InitiateSplitPaymentRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(
            new InitiateSplitPaymentCommand(id, request.PayerKey),
            cancellationToken));
    }

    [HttpPost("{id:guid}/split-payment/{paymentId:guid}/confirm-mock")]
    public async Task<ActionResult<ConfirmSplitMockPaymentResultDto>> ConfirmSplitMockPayment(
        Guid id,
        Guid paymentId,
        [FromBody] ConfirmMockPaymentRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(
            new ConfirmSplitMockPaymentCommand(id, paymentId, request.Authority),
            cancellationToken));
    }

    [HttpGet("status/{trackingCode}")]
    public async Task<ActionResult<OrderStatusDto>> GetStatus(
        string trackingCode,
        CancellationToken cancellationToken)
    {
        var order = await Mediator.Send(new GetOrderByTrackingCodeQuery(trackingCode), cancellationToken);
        if (order is null)
        {
            return NotFound();
        }

        return Ok(order);
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<CustomerOrderActionResultDto>> Cancel(
        Guid id,
        [FromBody] CancelCustomerOrderRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(
            new CancelCustomerOrderCommand(id, request.TrackingCode),
            cancellationToken));
    }

    [HttpPost("{id:guid}/reschedule")]
    public async Task<ActionResult<CustomerOrderActionResultDto>> Reschedule(
        Guid id,
        [FromBody] RescheduleCustomerOrderRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(
            new RescheduleCustomerOrderCommand(id, request.TrackingCode, request.DeliveryAt),
            cancellationToken));
    }
}

public record CancelCustomerOrderRequest(string TrackingCode);

public record RescheduleCustomerOrderRequest(string TrackingCode, DateTimeOffset DeliveryAt);

public record ConfirmMockPaymentRequest(string Authority);

public record InitiateSplitPaymentRequest(string PayerKey);
