using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Orders.Commands.ConfirmMockPayment;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Public payment gateway callback endpoint (GET &amp; POST) and active payment methods discovery.
/// Official callback URL for Iranian PSPs: https://sugarista.ir/api/payments/callback (Port 443).
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/payments")]
public sealed class PaymentsController : ControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ISender _mediator;

    public PaymentsController(IApplicationDbContext dbContext, ISender mediator)
    {
        _dbContext = dbContext;
        _mediator = mediator;
    }

    [HttpGet("active")]
    public async Task<IActionResult> GetActiveMethods(CancellationToken ct = default)
    {
        var active = await _dbContext.PaymentGatewayConfigs
            .AsNoTracking()
            .Where(g => g.IsEnabled)
            .OrderByDescending(g => g.IsDefault)
            .ThenBy(g => g.DisplayOrder)
            .ThenBy(g => g.Title)
            .Select(g => new
            {
                id = g.Id,
                key = g.Key,
                title = g.Title,
                providerType = g.ProviderType.ToString(),
                isDefault = g.IsDefault,
                isSandbox = g.IsSandbox,
                sandboxDefaultOutcome = g.SandboxDefaultOutcome.ToString(),
                sandboxDelayMs = g.SandboxDelayMs,
                description = g.Description,
            })
            .ToListAsync(ct);

        return Ok(new
        {
            hasOnlineGateway = active.Count > 0,
            callbackUrl = "https://sugarista.ir/api/payments/callback",
            methods = active,
        });
    }

    /// <summary>
    /// Standard bank / PSP callback endpoint accepting both GET (ZarinPal, Zibal, Sandbox)
    /// and POST form callbacks (BehPardakht Mellat, Saman SEP, Sadad, AsanPardakht).
    /// </summary>
    [HttpGet("callback")]
    [HttpPost("callback")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Callback(CancellationToken ct = default)
    {
        string? ReadParam(params string[] names)
        {
            foreach (var name in names)
            {
                if (Request.Query.TryGetValue(name, out var qv) && !string.IsNullOrWhiteSpace(qv))
                    return qv.ToString().Trim();
                if (Request.HasFormContentType && Request.Form.TryGetValue(name, out var fv) && !string.IsNullOrWhiteSpace(fv))
                    return fv.ToString().Trim();
            }
            return null;
        }

        var authority = ReadParam("Authority", "authority", "trackId", "RefNum", "RefId", "token");
        var status = ReadParam("Status", "status", "State", "ResCode", "sandboxStatus");
        var orderIdRaw = ReadParam("orderId", "OrderId", "pay", "ResNum");

        // If this is a sandbox callback with explicit OK status and valid orderId + authority, confirm it immediately
        if (Guid.TryParse(orderIdRaw, out var orderId) &&
            !string.IsNullOrWhiteSpace(authority) &&
            string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase))
        {
            var sandboxActive = await _dbContext.PaymentGatewayConfigs
                .AsNoTracking()
                .AnyAsync(g => g.IsEnabled && g.IsSandbox, ct);

            if (sandboxActive)
            {
                try
                {
                    var confirmed = await _mediator.Send(new ConfirmMockPaymentCommand(orderId, authority), ct);
                    return Redirect($"/menu.html?pay={orderId}&authority={Uri.EscapeDataString(authority)}&status=OK&tracking={Uri.EscapeDataString(confirmed.TrackingCode ?? "")}");
                }
                catch
                {
                    return Redirect($"/menu.html?pay={orderId}&authority={Uri.EscapeDataString(authority)}&status=NOK");
                }
            }
        }

        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(orderIdRaw)) qs.Add($"pay={Uri.EscapeDataString(orderIdRaw)}");
        if (!string.IsNullOrWhiteSpace(authority)) qs.Add($"authority={Uri.EscapeDataString(authority)}");
        if (!string.IsNullOrWhiteSpace(status)) qs.Add($"status={Uri.EscapeDataString(status)}");

        var redirectTarget = qs.Count > 0 ? $"/menu.html?{string.Join("&", qs)}" : "/menu.html";
        return Redirect(redirectTarget);
    }
}
