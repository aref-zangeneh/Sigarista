using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Sugarista.Application.Customers.Auth.Queries.GetCustomerAuthState;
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

namespace Sugarista.Api.Controllers;

[Route("api/orders")]
[EnableRateLimiting("checkout")]
public class OrdersController : ApiControllerBase
{
    [HttpPost("checkout")]
    public async Task<ActionResult<CreateOrderCheckoutResultDto>> Checkout(
        [FromBody] CreateOrderCheckoutCommand command,
        CancellationToken cancellationToken)
    {
        Guid? affiliateTrackingToken = null;
        if (Request.Cookies.TryGetValue(AffiliateRedirectController.AffiliateCookieName, out var rawToken) &&
            Guid.TryParse(rawToken, out var parsedToken))
        {
            affiliateTrackingToken = parsedToken;
        }

        Guid? authenticatedCustomerId = null;
        if (Request.Cookies.TryGetValue(CustomerAuthController.SessionCookieName, out var sessionToken) &&
            !string.IsNullOrWhiteSpace(sessionToken))
        {
            var authState = await Mediator.Send(new GetCustomerAuthStateQuery(sessionToken), cancellationToken);
            authenticatedCustomerId = authState?.CustomerId;
        }

        var enriched = command with
        {
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            AffiliateTrackingToken = command.AffiliateTrackingToken ?? affiliateTrackingToken,
            // Never trust client-supplied AuthenticatedCustomerId — always bind from verified HttpOnly cookie.
            AuthenticatedCustomerId = authenticatedCustomerId,
        };

        return Ok(await Mediator.Send(enriched, cancellationToken));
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

    /// <summary>
    /// Live Server-Sent Events (SSE) stream for customer order tracking.
    /// Pushes an update whenever admin changes the order's status or fulfillment stage,
    /// and automatically closes once the order reaches a terminal state.
    /// </summary>
    [HttpGet("status/{trackingCode}/stream")]
    [DisableRateLimiting]
    public async Task StreamStatus(
        string trackingCode,
        CancellationToken cancellationToken)
    {
        var initial = await Mediator.Send(new GetOrderByTrackingCodeQuery(trackingCode), cancellationToken);
        if (initial is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        Response.StatusCode = StatusCodes.Status200OK;
        Response.Headers.ContentType = "text/event-stream; charset=utf-8";
        Response.Headers.CacheControl = "no-cache, no-transform";
        Response.Headers["X-Accel-Buffering"] = "no";
        Response.Headers.Connection = "keep-alive";

        var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        string Signature(OrderStatusDto dto) =>
            $"{dto.Status}|{dto.FulfillmentStatus}|{dto.FulfillmentUpdatedAt:O}|{dto.ReadyAt:O}|{dto.AmountPaid}|{dto.DeliveryAt:O}";

        async Task PushAsync(OrderStatusDto dto)
        {
            var json = JsonSerializer.Serialize(dto, jsonOptions);
            await Response.WriteAsync($"event: order_status\ndata: {json}\n\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);
        }

        await PushAsync(initial);
        var lastSig = Signature(initial);
        var ticksSincePing = 0;

        static bool IsTerminal(OrderStatusDto dto) =>
            dto.FulfillmentStatus is "Completed" || dto.Status is "Cancelled" or "Failed";

        if (IsTerminal(initial))
        {
            return;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            var current = await Mediator.Send(new GetOrderByTrackingCodeQuery(trackingCode), cancellationToken);
            if (current is null) break;

            var sig = Signature(current);
            if (sig != lastSig)
            {
                lastSig = sig;
                ticksSincePing = 0;
                await PushAsync(current);
                if (IsTerminal(current)) break;
            }
            else if (++ticksSincePing >= 8)
            {
                ticksSincePing = 0;
                await Response.WriteAsync(": ping\n\n", cancellationToken);
                await Response.Body.FlushAsync(cancellationToken);
            }
        }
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
