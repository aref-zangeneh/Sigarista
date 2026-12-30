using System.Net;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Orders.Commands.ConfirmMockPayment;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Public payment gateway callback endpoint (GET &amp; POST), SEP auto-redirect handoff
/// page (preserving merchant Referer header per SEP PDF v3.6), and active payment methods discovery.
/// Official callback URL for Iranian PSPs: https://sugarista.ir/api/payments/callback (Port 443).
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/payments")]
public sealed class PaymentsController : ControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ISender _mediator;
    private readonly ISepPaymentService _sepPaymentService;

    public PaymentsController(
        IApplicationDbContext dbContext,
        ISender mediator,
        ISepPaymentService sepPaymentService)
    {
        _dbContext = dbContext;
        _mediator = mediator;
        _sepPaymentService = sepPaymentService;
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
    /// Renders an instant, minimal RTL handoff page on the merchant origin that submits
    /// the SEP Token via POST form (or GET link with Referer) to sep.shaparak.ir / neo-pg.sep.ir.
    /// </summary>
    [HttpGet("sep/redirect/{transactionId:guid}")]
    public async Task<IActionResult> SepRedirectHandoff(Guid transactionId, CancellationToken ct = default)
    {
        var tx = await _dbContext.PaymentTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == transactionId, ct);

        if (tx is null || string.IsNullOrWhiteSpace(tx.Token) || string.IsNullOrWhiteSpace(tx.TargetPaymentUrl))
        {
            return Redirect($"/menu?payment_error={Uri.EscapeDataString("تراکنش بانکی معتبر نیست یا یافت نشد.")}");
        }

        if (tx.Status != PaymentTransactionStatus.TokenIssued ||
            (tx.TokenExpiresAt.HasValue && DateTimeOffset.UtcNow > tx.TokenExpiresAt.Value))
        {
            return Redirect($"/menu?payment_error={Uri.EscapeDataString("مهلت توکن درگاه پرداخت به پایان رسیده است؛ لطفاً مجدداً اقدام کنید.")}");
        }

        var safeAction = WebUtility.HtmlEncode(tx.TargetPaymentUrl);
        var safeToken = WebUtility.HtmlEncode(tx.Token);
        var safeAmount = WebUtility.HtmlEncode(tx.AmountToman.ToString("N0"));

        if (string.Equals(tx.RedirectMethod, "GetSendToken", StringComparison.OrdinalIgnoreCase))
        {
            var sepChar = tx.TargetPaymentUrl.Contains('?') ? "&" : "?";
            var sendTokenUrl = $"{tx.TargetPaymentUrl}{sepChar}token={Uri.EscapeDataString(tx.Token)}";
            var safeLink = WebUtility.HtmlEncode(sendTokenUrl);

            var getHtml = $$"""
<!DOCTYPE html>
<html lang="fa" dir="rtl">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width,initial-scale=1" />
  <meta name="referrer" content="origin-when-cross-origin" />
  <title>انتقال به درگاه پرداخت سامان (سپ)</title>
  <style>
    body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;font-family:Tahoma,system-ui,sans-serif;background:#f7f8fa;color:#111827;padding:16px}
    .card{background:#fff;border:1px solid #e5e7eb;border-radius:16px;padding:28px 24px;max-width:380px;width:100%;text-align:center;box-shadow:0 10px 30px rgba(0,0,0,.06)}
    .spin{width:34px;height:34px;border:3px solid #e5e7eb;border-top-color:#0ea5e9;border-radius:50%;margin:0 auto 14px;animation:s .8s linear infinite}
    @keyframes s { to { transform: rotate(360deg); } }
    h1{font-size:16px;margin:0 0 8px}
    p{font-size:13px;color:#6b7280;margin:0 0 18px;line-height:1.7}
    a.btn{display:inline-block;background:#0ea5e9;color:#fff;text-decoration:none;padding:10px 20px;border-radius:10px;font-size:13px;font-weight:700}
  </style>
</head>
<body>
  <div class="card">
    <div class="spin"></div>
    <h1>در حال انتقال به درگاه پرداخت سامان (سپ)</h1>
    <p>مبلغ قابل پرداخت: <strong>{{safeAmount}} تومان</strong><br/>لطفاً چند لحظه صبر کنید…</p>
    <a id="sepGo" class="btn" href="{{safeLink}}">ورود به درگاه پرداخت</a>
  </div>
  <script>document.getElementById('sepGo').click();</script>
</body>
</html>
""";
            return Content(getHtml, "text/html; charset=utf-8");
        }

        var getMethodInput = tx.GetMethodCallback
            ? "<input type=\"hidden\" name=\"GetMethod\" value=\"true\" />"
            : string.Empty;

        var postHtml = $$"""
<!DOCTYPE html>
<html lang="fa" dir="rtl">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width,initial-scale=1" />
  <meta name="referrer" content="origin-when-cross-origin" />
  <title>انتقال به درگاه پرداخت سامان (سپ)</title>
  <style>
    body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;font-family:Tahoma,system-ui,sans-serif;background:#f7f8fa;color:#111827;padding:16px}
    .card{background:#fff;border:1px solid #e5e7eb;border-radius:16px;padding:28px 24px;max-width:380px;width:100%;text-align:center;box-shadow:0 10px 30px rgba(0,0,0,.06)}
    .spin{width:34px;height:34px;border:3px solid #e5e7eb;border-top-color:#0ea5e9;border-radius:50%;margin:0 auto 14px;animation:s .8s linear infinite}
    @keyframes s { to { transform: rotate(360deg); } }
    h1{font-size:16px;margin:0 0 8px}
    p{font-size:13px;color:#6b7280;margin:0 0 18px;line-height:1.7}
    button{background:#0ea5e9;color:#fff;border:none;padding:10px 20px;border-radius:10px;font-size:13px;font-weight:700;cursor:pointer;font-family:inherit}
  </style>
</head>
<body>
  <div class="card">
    <div class="spin"></div>
    <h1>در حال انتقال امن به درگاه پرداخت سامان (سپ)</h1>
    <p>مبلغ قابل پرداخت: <strong>{{safeAmount}} تومان</strong><br/>لطفاً تا انتقال خودکار صبر کنید…</p>
    <form id="sepForm" method="post" action="{{safeAction}}">
      <input type="hidden" name="Token" value="{{safeToken}}" />
      {{getMethodInput}}
      <button type="submit">ادامه به صفحه پرداخت</button>
    </form>
  </div>
  <script>document.getElementById('sepForm').submit();</script>
</body>
</html>
""";
        return Content(postHtml, "text/html; charset=utf-8");
    }

    /// <summary>
    /// Standard bank / PSP callback endpoint accepting both POST form callbacks (Saman SEP default, BehPardakht)
    /// and GET query callbacks (Saman SEP with GetMethod=true, ZarinPal, Zibal, Sandbox).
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
                if (Request.HasFormContentType && Request.Form.TryGetValue(name, out var fv) && !string.IsNullOrWhiteSpace(fv))
                    return fv.ToString().Trim();
                if (Request.Query.TryGetValue(name, out var qv) && !string.IsNullOrWhiteSpace(qv))
                    return qv.ToString().Trim();
            }
            return null;
        }

        static int? TryParseInt(string? raw) => int.TryParse(raw, out var val) ? val : null;
        static long? TryParseLong(string? raw) => long.TryParse(raw, out var val) ? val : null;

        // 1. Detect Saman SEP callback (by ResNum or State/RefNum/MID/TerminalId)
        var resNum = ReadParam("ResNum", "resnum");
        var sepState = ReadParam("State", "state");
        var sepRefNum = ReadParam("RefNum", "refnum");
        var sepMid = ReadParam("MID", "mid");
        var sepTerminalId = ReadParam("TerminalId", "terminalid");

        var isSepCallback = !string.IsNullOrWhiteSpace(resNum)
            && (!string.IsNullOrWhiteSpace(sepState)
                || !string.IsNullOrWhiteSpace(sepRefNum)
                || !string.IsNullOrWhiteSpace(sepMid)
                || !string.IsNullOrWhiteSpace(sepTerminalId)
                || await _dbContext.PaymentTransactions.AsNoTracking().AnyAsync(t => t.ResNum == resNum, ct));

        if (isSepCallback)
        {
            var payload = new SepCallbackPayload(
                Mid: sepMid,
                TerminalId: sepTerminalId,
                State: sepState,
                Status: TryParseInt(ReadParam("Status", "status")),
                RefNum: sepRefNum,
                ResNum: resNum,
                Rrn: ReadParam("RRN", "Rrn", "rrn"),
                TraceNo: ReadParam("TraceNo", "traceno"),
                Amount: TryParseLong(ReadParam("Amount", "amount")),
                Wage: TryParseLong(ReadParam("Wage", "wage")),
                AffectiveAmount: TryParseLong(ReadParam("AffectiveAmount", "affectiveamount")),
                SecurePan: ReadParam("SecurePan", "securepan"),
                HashedCardNumber: ReadParam("HashedCardNumber", "hashedcardnumber"),
                Token: ReadParam("Token", "token"));

            var sepResult = await _sepPaymentService.HandleCallbackAndVerifyAsync(payload, ct);

            if (sepResult.IsSuccessful)
            {
                if (sepResult.IsSplitPayment && sepResult.OrderId.HasValue)
                {
                    return Redirect($"/menu?split={sepResult.OrderId.Value}&status=OK");
                }

                var successQs = new List<string> { "order=success" };
                if (!string.IsNullOrWhiteSpace(sepResult.TrackingCode))
                    successQs.Add($"code={Uri.EscapeDataString(sepResult.TrackingCode)}");
                if (!string.IsNullOrWhiteSpace(sepResult.Rrn))
                    successQs.Add($"rrn={Uri.EscapeDataString(sepResult.Rrn)}");
                return Redirect($"/menu?{string.Join("&", successQs)}");
            }

            var failQs = new List<string>
            {
                $"payment_error={Uri.EscapeDataString(sepResult.Message)}",
            };
            if (!string.IsNullOrWhiteSpace(sepResult.TrackingCode))
                failQs.Add($"code={Uri.EscapeDataString(sepResult.TrackingCode)}");
            return Redirect($"/menu?{string.Join("&", failQs)}");
        }

        // 2. Sandbox / Generic PSP callback path
        var authority = ReadParam("Authority", "authority", "trackId", "RefNum", "RefId", "token");
        var status = ReadParam("Status", "status", "State", "ResCode", "sandboxStatus");
        var orderIdRaw = ReadParam("orderId", "OrderId", "pay", "ResNum");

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
                    return Redirect($"/menu?order=success&code={Uri.EscapeDataString(confirmed.TrackingCode ?? "")}");
                }
                catch
                {
                    return Redirect($"/menu?payment_error={Uri.EscapeDataString("تایید پرداخت سندباکس ناموفق بود.")}");
                }
            }
        }

        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(orderIdRaw)) qs.Add($"pay={Uri.EscapeDataString(orderIdRaw)}");
        if (!string.IsNullOrWhiteSpace(authority)) qs.Add($"authority={Uri.EscapeDataString(authority)}");
        if (!string.IsNullOrWhiteSpace(status)) qs.Add($"status={Uri.EscapeDataString(status)}");

        var redirectTarget = qs.Count > 0 ? $"/menu?{string.Join("&", qs)}" : "/menu";
        return Redirect(redirectTarget);
    }
}
