using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Dual-mode SaaS subscription payment gateway:
/// - <c>Mock</c>: instant local/staging flow redirecting straight to callback with Status=OK.
/// - <c>Zarinpal</c>: live Zarinpal v4 API (supports both production and sandbox).
/// </summary>
public sealed class SaasPaymentGateway : ISaasPaymentGateway
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SaasBillingOptions _options;
    private readonly ILogger<SaasPaymentGateway> _logger;

    public SaasPaymentGateway(
        IHttpClientFactory httpClientFactory,
        IOptions<SaasBillingOptions> options,
        ILogger<SaasPaymentGateway> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<SaasPaymentInitResult> InitiatePaymentAsync(
        long amountToman,
        string description,
        string callbackUrl,
        string? mobile,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(_options.Provider, "Zarinpal", StringComparison.OrdinalIgnoreCase))
        {
            var mockAuthority = $"MOCK-{Guid.NewGuid():N}";
            var sep = callbackUrl.Contains('?') ? "&" : "?";
            var mockUrl = $"{callbackUrl}{sep}Authority={Uri.EscapeDataString(mockAuthority)}&Status=OK";
            return new SaasPaymentInitResult(true, "Mock", mockAuthority, mockUrl, null);
        }

        if (string.IsNullOrWhiteSpace(_options.ZarinpalMerchantId))
        {
            return new SaasPaymentInitResult(false, "Zarinpal", null, null, "شناسه پذیرنده زرین‌پال (SaasBilling:ZarinpalMerchantId) تنظیم نشده است.");
        }

        var baseHost = _options.ZarinpalSandbox ? "https://sandbox.zarinpal.com" : "https://payment.zarinpal.com";
        var client = _httpClientFactory.CreateClient();

        var payload = new
        {
            merchant_id = _options.ZarinpalMerchantId.Trim(),
            amount = amountToman * 10L, // Zarinpal v4 expects Rials
            description,
            callback_url = callbackUrl,
            metadata = string.IsNullOrWhiteSpace(mobile) ? null : new { mobile },
        };

        try
        {
            using var response = await client.PostAsJsonAsync(
                $"{baseHost}/pg/v4/payment/request.json",
                payload,
                cancellationToken);

            using var doc = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);

            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.Object &&
                data.TryGetProperty("code", out var codeEl) &&
                codeEl.GetInt32() == 100 &&
                data.TryGetProperty("authority", out var authEl))
            {
                var authority = authEl.GetString()!;
                var startPayUrl = $"{baseHost}/pg/StartPay/{authority}";
                return new SaasPaymentInitResult(true, "Zarinpal", authority, startPayUrl, null);
            }

            return new SaasPaymentInitResult(false, "Zarinpal", null, null, "درگاه پرداخت زرین‌پال درخواست را رد کرد.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Zarinpal SaaS payment initiation failed.");
            return new SaasPaymentInitResult(false, "Zarinpal", null, null, "خطا در برقراری ارتباط با درگاه پرداخت.");
        }
    }

    public async Task<SaasPaymentVerifyResult> VerifyPaymentAsync(
        string authority,
        long expectedAmountToman,
        CancellationToken cancellationToken = default)
    {
        if (authority.StartsWith("MOCK-", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(_options.Provider, "Zarinpal", StringComparison.OrdinalIgnoreCase))
        {
            var refId = $"MOCKREF-{DateTime.UtcNow:yyyyMMddHHmmss}";
            return new SaasPaymentVerifyResult(true, refId, null);
        }

        if (string.IsNullOrWhiteSpace(_options.ZarinpalMerchantId))
        {
            return new SaasPaymentVerifyResult(false, null, "شناسه پذیرنده زرین‌پال تنظیم نشده است.");
        }

        var baseHost = _options.ZarinpalSandbox ? "https://sandbox.zarinpal.com" : "https://payment.zarinpal.com";
        var client = _httpClientFactory.CreateClient();

        var payload = new
        {
            merchant_id = _options.ZarinpalMerchantId.Trim(),
            amount = expectedAmountToman * 10L,
            authority,
        };

        try
        {
            using var response = await client.PostAsJsonAsync(
                $"{baseHost}/pg/v4/payment/verify.json",
                payload,
                cancellationToken);

            using var doc = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);

            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.Object &&
                data.TryGetProperty("code", out var codeEl))
            {
                var code = codeEl.GetInt32();
                // 100 = verified now, 101 = already verified (idempotent)
                if (code is 100 or 101)
                {
                    var refId = data.TryGetProperty("ref_id", out var refEl)
                        ? refEl.ToString()
                        : authority;
                    return new SaasPaymentVerifyResult(true, refId, null);
                }
            }

            return new SaasPaymentVerifyResult(false, null, "تراکنش توسط درگاه پرداخت تایید نشد.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Zarinpal SaaS payment verification failed for authority {Authority}.", authority);
            return new SaasPaymentVerifyResult(false, null, "خطا در تایید تراکنش با درگاه پرداخت.");
        }
    }
}
