using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Options;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.Orders.Commands.ConfirmMockPayment;
using Sugarista.Application.Payments;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Infrastructure.Payments;

public sealed class SepPaymentService : ISepPaymentService
{
    private static readonly JsonSerializerOptions SepJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _httpClient;
    private readonly IApplicationDbContext _dbContext;
    private readonly IOrderPaymentFinalizer _paymentFinalizer;
    private readonly PaymentOptions _paymentOptions;
    private readonly ILogger<SepPaymentService> _logger;

    public SepPaymentService(
        HttpClient httpClient,
        IApplicationDbContext dbContext,
        IOrderPaymentFinalizer paymentFinalizer,
        IOptions<PaymentOptions> paymentOptions,
        ILogger<SepPaymentService> logger)
    {
        _httpClient = httpClient;
        _dbContext = dbContext;
        _paymentFinalizer = paymentFinalizer;
        _paymentOptions = paymentOptions.Value;
        _logger = logger;
    }

    public async Task<PaymentRequestResult> RequestTokenAsync(
        PaymentGatewayConfig config,
        Order order,
        Guid? orderPaymentId,
        decimal amountToman,
        string? customerPhone,
        CancellationToken cancellationToken = default)
    {
        var sepOptions = SepGatewayOptions.Parse(config.SettingsJson);
        var validationErrors = sepOptions.Validate(config.MerchantId, config.CallbackUrl);
        if (validationErrors.Count > 0)
        {
            throw new DomainException($"تنظیمات درگاه سامان (سپ) ناقص است: {validationErrors[0]}");
        }

        var terminalId = config.MerchantId!.Trim();
        var amountRials = (long)Math.Round(amountToman * sepOptions.AmountMultiplier, 0, MidpointRounding.AwayFromZero);
        if (amountRials <= 0)
        {
            throw new DomainException("مبلغ تراکنش بانکی باید بزرگ‌تر از صفر باشد.");
        }

        var resNum = BuildUniqueResNum(order.TrackingCode);
        var cellNumber = sepOptions.SendCellNumber
            ? SepGatewayOptions.NormalizeIranCellNumber(customerPhone ?? order.CustomerPhone)
            : null;
        long? randomSessionKey = sepOptions.UseTxnRandomSessionKey
            ? RandomNumberGenerator.GetInt32(100_000, 999_999_999)
            : null;

        var settlementEntries = SepSettlementCalculator.BuildSettlementPayload(amountRials, sepOptions);
        var resNum1 = ResolveResNumTag(sepOptions.ResNum1Template, order);
        var resNum2 = ResolveResNumTag(sepOptions.ResNum2Template, order);
        var resNum3 = ResolveResNumTag(sepOptions.ResNum3Template, order);
        var resNum4 = ResolveResNumTag(sepOptions.ResNum4Template, order);

        var payload = new Dictionary<string, object?>
        {
            ["action"] = "token",
            ["TerminalId"] = terminalId,
            ["Amount"] = amountRials,
            ["ResNum"] = resNum,
            ["RedirectUrl"] = config.CallbackUrl.Trim(),
        };

        if (!string.IsNullOrWhiteSpace(cellNumber))
        {
            payload["CellNumber"] = cellNumber;
        }

        if (sepOptions.TokenExpiryInMin != 20)
        {
            payload["TokenExpiryInMin"] = sepOptions.TokenExpiryInMin;
        }

        if (sepOptions.WageRials > 0)
        {
            payload["Wage"] = sepOptions.WageRials;
        }

        if (randomSessionKey.HasValue)
        {
            payload["TxnRandomSessionKey"] = randomSessionKey.Value;
        }

        if (sepOptions.AllowedCardHashes.Count > 0)
        {
            payload["HashedCardNumber"] = string.Join("|", sepOptions.AllowedCardHashes);
        }

        if (sepOptions.SettlementMode == "Government")
        {
            payload["TranType"] = "Government";
        }

        if (settlementEntries.Count > 0)
        {
            payload["SettlementIbanInfo"] = settlementEntries.Select(e =>
            {
                var item = new Dictionary<string, object>
                {
                    ["IBAN"] = e.IBAN,
                    ["Amount"] = e.Amount,
                };
                if (!string.IsNullOrWhiteSpace(e.PurchaseId))
                {
                    item["PurchaseId"] = e.PurchaseId;
                }
                return item;
            }).ToList();
        }

        if (!string.IsNullOrWhiteSpace(resNum1)) payload["ResNum1"] = resNum1;
        if (!string.IsNullOrWhiteSpace(resNum2)) payload["ResNum2"] = resNum2;
        if (!string.IsNullOrWhiteSpace(resNum3)) payload["ResNum3"] = resNum3;
        if (!string.IsNullOrWhiteSpace(resNum4)) payload["ResNum4"] = resNum4;

        var metaSnapshot = JsonSerializer.Serialize(new
        {
            settlementMode = sepOptions.SettlementMode,
            settlementCount = settlementEntries.Count,
            useNeoPg = sepOptions.UseNeoPg,
            resNum1,
            resNum2,
            resNum3,
            resNum4,
        }, SepJsonOptions);

        var tx = PaymentTransaction.CreateInitiated(
            gatewayConfigId: config.Id,
            providerType: PaymentGatewayProviderType.Saman,
            orderId: order.Id,
            orderPaymentId: orderPaymentId,
            trackingCode: order.TrackingCode,
            resNum: resNum,
            amountToman: amountToman,
            amountRials: amountRials,
            wageRials: sepOptions.WageRials,
            terminalNumber: terminalId,
            redirectMethod: sepOptions.RedirectMethod,
            getMethodCallback: sepOptions.GetMethodCallback,
            txnRandomSessionKey: randomSessionKey,
            cellNumber: cellNumber,
            metaJson: metaSnapshot);

        _dbContext.PaymentTransactions.Add(tx);
        await _dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, sepOptions.TokenEndpointUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload, SepJsonOptions), Encoding.UTF8, "application/json"),
            };

            using var response = await _httpClient.SendAsync(req, cancellationToken);
            var rawBody = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errMsg = $"پاسخ ناموفق از سرویس دریافت توکن سپ (HTTP {(int)response.StatusCode}).";
                tx.MarkFailed(errMsg);
                await _dbContext.SaveChangesAsync(cancellationToken);
                _logger.LogWarning("SEP token request failed with HTTP {Status} for ResNum {ResNum}: {Body}",
                    (int)response.StatusCode, resNum, TruncateForLog(rawBody));
                throw new DomainException(errMsg);
            }

            var tokenResponse = JsonSerializer.Deserialize<SepTokenApiResponse>(rawBody, SepJsonOptions);
            if (tokenResponse is null || tokenResponse.Status != 1 || string.IsNullOrWhiteSpace(tokenResponse.Token))
            {
                var codeText = tokenResponse?.ErrorCode;
                var bankMsg = !string.IsNullOrWhiteSpace(tokenResponse?.ErrorDesc)
                    ? tokenResponse.ErrorDesc
                    : int.TryParse(codeText, out var parsedCode)
                        ? SepStatusMessages.DescribeCallbackState(null, parsedCode)
                        : "دریافت توکن از درگاه پرداخت الکترونیک سامان ناموفق بود.";

                tx.MarkFailed($"{bankMsg}{(string.IsNullOrWhiteSpace(codeText) ? "" : $" (کد {codeText})")}");
                await _dbContext.SaveChangesAsync(cancellationToken);
                throw new DomainException(bankMsg);
            }

            // Neo-PG support (official SEP neo-pg PDF pages 3-4): honor X-IPG-Url header if enabled
            var targetPaymentUrl = sepOptions.RedirectMethod == "GetSendToken"
                ? sepOptions.SendTokenUrl
                : sepOptions.PaymentPageUrl;

            if (sepOptions.UseNeoPg &&
                response.Headers.TryGetValues("X-IPG-Url", out var neoValues))
            {
                var neoUrl = neoValues.FirstOrDefault()?.Trim();
                if (!string.IsNullOrWhiteSpace(neoUrl) &&
                    Uri.TryCreate(neoUrl, UriKind.Absolute, out var parsedNeo) &&
                    parsedNeo.Scheme == Uri.UriSchemeHttps)
                {
                    targetPaymentUrl = neoUrl;
                }
            }

            tx.MarkTokenIssued(tokenResponse.Token, targetPaymentUrl, sepOptions.TokenExpiryInMin);
            await _dbContext.SaveChangesAsync(cancellationToken);

            var redirectBase = ResolvePublicOrigin(config.CallbackUrl);
            var handoffUrl = $"{redirectBase}/api/payments/sep/redirect/{tx.Id}";
            return new PaymentRequestResult(resNum, handoffUrl);
        }
        catch (DomainException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            tx.MarkFailed($"خطا در ارتباط با درگاه سامان (سپ): {ex.Message}");
            await _dbContext.SaveChangesAsync(cancellationToken);
            _logger.LogError(ex, "SEP token request exception for ResNum {ResNum}.", resNum);
            throw new DomainException("ارتباط با درگاه پرداخت الکترونیک سامان برقرار نشد. لطفاً مجدداً تلاش کنید.");
        }
    }

    public async Task<SepCallbackHandleResult> HandleCallbackAndVerifyAsync(
        SepCallbackPayload callback,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(callback.ResNum))
        {
            return new SepCallbackHandleResult(false, null, null, null, callback.RefNum, callback.Rrn, callback.TraceNo, callback.SecurePan,
                "شماره خرید (ResNum) از درگاه بانکی دریافت نشد.");
        }

        var resNum = callback.ResNum.Trim();
        var tx = await _dbContext.PaymentTransactions
            .FirstOrDefaultAsync(t => t.ResNum == resNum, cancellationToken);

        if (tx is null)
        {
            return new SepCallbackHandleResult(false, null, null, null, callback.RefNum, callback.Rrn, callback.TraceNo, callback.SecurePan,
                "تراکنش متناظر با شماره خرید ارسالی یافت نشد.");
        }

        // Idempotent: if already verified, return success cleanly without re-charging or double-finalizing.
        if (tx.Status == PaymentTransactionStatus.Verified)
        {
            return new SepCallbackHandleResult(true, tx.OrderId, tx.TrackingCode, tx.Id, tx.RefNum, tx.Rrn, tx.TraceNo, tx.MaskedPan,
                "تراکنش قبلاً با موفقیت تایید شده است.", IsSplitPayment: tx.OrderPaymentId.HasValue);
        }

        // Validate TerminalId if sent by bank
        var incomingTerminal = !string.IsNullOrWhiteSpace(callback.TerminalId) ? callback.TerminalId.Trim() : callback.Mid?.Trim();
        if (!string.IsNullOrWhiteSpace(incomingTerminal) &&
            !string.IsNullOrWhiteSpace(tx.TerminalNumber) &&
            !string.Equals(incomingTerminal, tx.TerminalNumber, StringComparison.Ordinal))
        {
            tx.MarkFailed($"عدم تطابق شماره ترمینال در کال‌بک ({incomingTerminal} != {tx.TerminalNumber}).");
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new SepCallbackHandleResult(false, tx.OrderId, tx.TrackingCode, tx.Id, callback.RefNum, callback.Rrn, callback.TraceNo, callback.SecurePan,
                "شماره ترمینال بازگشتی از درگاه نامعتبر است.", IsSplitPayment: tx.OrderPaymentId.HasValue);
        }

        var isOkState = string.Equals(callback.State?.Trim(), "OK", StringComparison.OrdinalIgnoreCase)
            || callback.Status == 2;

        if (!isOkState || string.IsNullOrWhiteSpace(callback.RefNum))
        {
            var reason = SepStatusMessages.DescribeCallbackState(callback.State, callback.Status);
            tx.RecordCallback(null, callback.State, callback.Status, callback.Rrn, callback.TraceNo, callback.SecurePan, callback.HashedCardNumber, incomingTerminal);
            if (callback.Status == 1 || string.Equals(callback.State?.Trim(), "CanceledByUser", StringComparison.OrdinalIgnoreCase))
            {
                tx.MarkCancelled(reason);
            }
            else
            {
                tx.MarkFailed(reason);
            }

            await MarkOrderOrSplitPaymentFailedAsync(tx, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return new SepCallbackHandleResult(false, tx.OrderId, tx.TrackingCode, tx.Id, null, callback.Rrn, callback.TraceNo, callback.SecurePan,
                reason, IsSplitPayment: tx.OrderPaymentId.HasValue);
        }

        var refNum = callback.RefNum.Trim();

        // CRITICAL ANTI-DOUBLE-SPENDING CHECK (SEP PDF v3.6 pages 15 & 20):
        // SEP does not block verifying the same RefNum twice across different ResNums.
        var refNumAlreadyUsed = await _dbContext.PaymentTransactions
            .AsNoTracking()
            .AnyAsync(t => t.RefNum == refNum && t.Id != tx.Id, cancellationToken);

        if (refNumAlreadyUsed)
        {
            tx.MarkDoubleSpendBlocked(refNum);
            await MarkOrderOrSplitPaymentFailedAsync(tx, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            _logger.LogCritical(
                "SECURITY ALERT: Blocked SEP Double-Spending attempt! RefNum {RefNum} was replayed for Order {OrderId} (ResNum {ResNum}).",
                refNum, tx.OrderId, tx.ResNum);

            return new SepCallbackHandleResult(false, tx.OrderId, tx.TrackingCode, tx.Id, null, callback.Rrn, callback.TraceNo, callback.SecurePan,
                "رسید دیجیتالی ارسالی قبلاً برای سفارش دیگری استفاده شده است و تراکنش مسدود شد.",
                IsSplitPayment: tx.OrderPaymentId.HasValue,
                IsDoubleSpendAttempt: true);
        }

        // Persist RefNum + callback snapshot BEFORE calling VerifyTransaction (PDF page 16 step 8)
        tx.RecordCallback(refNum, callback.State, callback.Status, callback.Rrn, callback.TraceNo, callback.SecurePan, callback.HashedCardNumber, incomingTerminal);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var config = tx.GatewayConfigId.HasValue
            ? await _dbContext.PaymentGatewayConfigs.AsNoTracking().FirstOrDefaultAsync(g => g.Id == tx.GatewayConfigId.Value, cancellationToken)
            : await _dbContext.PaymentGatewayConfigs.AsNoTracking().FirstOrDefaultAsync(g => g.ProviderType == PaymentGatewayProviderType.Saman && g.IsEnabled, cancellationToken);

        var sepOptions = SepGatewayOptions.Parse(config?.SettingsJson);
        var terminalNumberStr = tx.TerminalNumber ?? config?.MerchantId ?? string.Empty;
        if (!long.TryParse(terminalNumberStr, out var terminalNumberInt64))
        {
            tx.MarkFailed("شماره ترمینال معتبر برای تایید تراکنش یافت نشد.");
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new SepCallbackHandleResult(false, tx.OrderId, tx.TrackingCode, tx.Id, refNum, tx.Rrn, tx.TraceNo, tx.MaskedPan,
                "خطای پیکربندی ترمینال درگاه سامان.", IsSplitPayment: tx.OrderPaymentId.HasValue);
        }

        // Call SEP VerifyTransaction with automatic retries ONLY on network timeout / 5xx (PDF page 20 note ب)
        var verifyResp = await CallVerifyWithRetryAsync(
            sepOptions.VerifyEndpointUrl,
            refNum,
            terminalNumberInt64,
            tx.TxnRandomSessionKey,
            sepOptions.VerifyRetryCount,
            cancellationToken);

        if (verifyResp is null)
        {
            tx.MarkFailed("پاسخی از سرویس تایید تراکنش سپ دریافت نشد. مبلغ کسرشده ظرف ۷۲ ساعت به حساب شما بازمی‌گردد.");
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new SepCallbackHandleResult(false, tx.OrderId, tx.TrackingCode, tx.Id, refNum, tx.Rrn, tx.TraceNo, tx.MaskedPan,
                "ارتباط با سرویس تایید بانک سامان برقرار نشد. در صورت کسر وجه، مبلغ به صورت خودکار به حساب شما بازمی‌گردد.",
                IsSplitPayment: tx.OrderPaymentId.HasValue);
        }

        if (!verifyResp.Success || verifyResp.ResultCode != 0)
        {
            var errMsg = SepStatusMessages.DescribeVerifyOrReverseCode(verifyResp.ResultCode, verifyResp.ResultDescription);
            tx.MarkFailed(errMsg, verifyResp.ResultCode, verifyResp.ResultDescription);
            await MarkOrderOrSplitPaymentFailedAsync(tx, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new SepCallbackHandleResult(false, tx.OrderId, tx.TrackingCode, tx.Id, refNum, tx.Rrn, tx.TraceNo, tx.MaskedPan,
                errMsg, IsSplitPayment: tx.OrderPaymentId.HasValue);
        }

        var detail = verifyResp.TransactionDetail;
        if (detail is not null && detail.TerminalNumber > 0 && detail.TerminalNumber != terminalNumberInt64)
        {
            tx.MarkFailed($"عدم تطابق شماره ترمینال در پاسخ Verify ({detail.TerminalNumber} != {terminalNumberInt64}).", verifyResp.ResultCode, verifyResp.ResultDescription);
            await MarkOrderOrSplitPaymentFailedAsync(tx, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new SepCallbackHandleResult(false, tx.OrderId, tx.TrackingCode, tx.Id, refNum, tx.Rrn, tx.TraceNo, tx.MaskedPan,
                "شماره ترمینال تاییدشده با ترمینال فروشگاه مطابقت ندارد.", IsSplitPayment: tx.OrderPaymentId.HasValue);
        }

        // Strict Amount Check (PDF page 15 Cases A & B): compare verified Rial amount with expected (AmountRials + WageRials)
        var expectedRials = tx.AmountRials + tx.WageRials;
        var verifiedOriginal = detail?.ResolvedOriginalAmount ?? detail?.AffectiveAmount ?? 0L;
        var verifiedAffective = detail?.AffectiveAmount ?? verifiedOriginal;

        if (verifiedOriginal != expectedRials)
        {
            // Case B: Amount mismatch — DO NOT deliver goods; reverse immediately!
            _logger.LogCritical(
                "SEP amount mismatch for Order {OrderId} (ResNum {ResNum}, RefNum {RefNum}): expected {Expected} Rials, verified {Actual} Rials. Auto-reversing!",
                tx.OrderId, tx.ResNum, refNum, expectedRials, verifiedOriginal);

            var autoReverse = await CallReverseAsync(sepOptions.ReverseEndpointUrl, refNum, terminalNumberInt64, cancellationToken);
            tx.MarkAmountMismatchReversed(expectedRials, verifiedOriginal, autoReverse?.ResultCode, autoReverse?.ResultDescription);
            await MarkOrderOrSplitPaymentFailedAsync(tx, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return new SepCallbackHandleResult(false, tx.OrderId, tx.TrackingCode, tx.Id, refNum, detail?.Rrn ?? tx.Rrn, detail?.StraceNo ?? tx.TraceNo, detail?.MaskedPan ?? tx.MaskedPan,
                "مبلغ تراکنش بانکی با مبلغ سفارش مطابقت نداشت و درخواست برگشت وجه ثبت شد.",
                IsSplitPayment: tx.OrderPaymentId.HasValue);
        }

        // Case A: Verified & exact match -> finalize order!
        tx.MarkVerified(
            verifyResp.ResultCode,
            verifyResp.ResultDescription,
            verifiedOriginal,
            verifiedAffective,
            detail?.Rrn,
            detail?.StraceNo,
            detail?.MaskedPan,
            detail?.HashedPan);

        await FinalizeVerifiedOrderOrSplitAsync(tx, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new SepCallbackHandleResult(
            IsSuccessful: true,
            OrderId: tx.OrderId,
            TrackingCode: tx.TrackingCode,
            TransactionId: tx.Id,
            RefNum: tx.RefNum,
            Rrn: tx.Rrn,
            TraceNo: tx.TraceNo,
            MaskedPan: tx.MaskedPan,
            Message: "پرداخت با موفقیت تایید و سفارش شما ثبت شد.",
            IsSplitPayment: tx.OrderPaymentId.HasValue);
    }

    public async Task<SepReverseResult> ReverseTransactionAsync(
        Guid transactionId,
        CancellationToken cancellationToken = default)
    {
        var tx = await _dbContext.PaymentTransactions
            .FirstOrDefaultAsync(t => t.Id == transactionId, cancellationToken);

        if (tx is null)
        {
            return new SepReverseResult(false, null, "تراکنش موردنظر یافت نشد.");
        }

        if (tx.Status != PaymentTransactionStatus.Verified)
        {
            return new SepReverseResult(false, null, "فقط تراکنش‌های تاییدشده (Verified) قابل برگشت وجه (Reverse) هستند.");
        }

        if (string.IsNullOrWhiteSpace(tx.RefNum))
        {
            return new SepReverseResult(false, null, "رسید دیجیتالی (RefNum) برای این تراکنش ثبت نشده است.");
        }

        // SEP PDF v3.6 page 18: Reverse is allowed up to 50 minutes after transaction time
        var referenceTime = tx.VerifiedAt ?? tx.CreatedAt;
        if (DateTimeOffset.UtcNow - referenceTime > TimeSpan.FromMinutes(50))
        {
            return new SepReverseResult(false, null, "مهلت ۵۰ دقیقه‌ای برگشت وجه (Reverse) درگاه سامان برای این تراکنش به پایان رسیده است.");
        }

        var config = tx.GatewayConfigId.HasValue
            ? await _dbContext.PaymentGatewayConfigs.AsNoTracking().FirstOrDefaultAsync(g => g.Id == tx.GatewayConfigId.Value, cancellationToken)
            : null;
        var sepOptions = SepGatewayOptions.Parse(config?.SettingsJson);

        var terminalStr = tx.TerminalNumber ?? config?.MerchantId ?? string.Empty;
        if (!long.TryParse(terminalStr, out var terminalNumber))
        {
            return new SepReverseResult(false, null, "شماره ترمینال معتبر برای ارسال درخواست برگشت وجه یافت نشد.");
        }

        var reverseResp = await CallReverseAsync(sepOptions.ReverseEndpointUrl, tx.RefNum, terminalNumber, cancellationToken);
        if (reverseResp is null)
        {
            return new SepReverseResult(false, null, "پاسخی از سرویس برگشت تراکنش سپ دریافت نشد.");
        }

        var msg = SepStatusMessages.DescribeVerifyOrReverseCode(reverseResp.ResultCode, reverseResp.ResultDescription);
        if (reverseResp.Success && reverseResp.ResultCode == 0)
        {
            tx.MarkReversed(reverseResp.ResultCode, reverseResp.ResultDescription);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return new SepReverseResult(true, reverseResp.ResultCode, "درخواست برگشت وجه (Reverse) با موفقیت در درگاه سامان ثبت شد.");
        }

        return new SepReverseResult(false, reverseResp.ResultCode, msg);
    }

    public async Task<SepGatewayHealthTestResult> TestGatewayAsync(
        PaymentGatewayConfig config,
        CancellationToken cancellationToken = default)
    {
        var sepOptions = SepGatewayOptions.Parse(config.SettingsJson);
        var errors = sepOptions.Validate(config.MerchantId, config.CallbackUrl);
        var sw = Stopwatch.StartNew();

        if (errors.Count > 0)
        {
            return new SepGatewayHealthTestResult(
                ConfigValid: false,
                EndpointReachable: false,
                HttpStatusCode: null,
                LatencyMs: sw.ElapsedMilliseconds,
                ValidationErrors: errors,
                Summary: $"تنظیمات درگاه سامان دارای {errors.Count} خطا است.");
        }

        try
        {
            using var headReq = new HttpRequestMessage(HttpMethod.Get, sepOptions.TokenEndpointUrl);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(8));
            using var resp = await _httpClient.SendAsync(headReq, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            sw.Stop();

            return new SepGatewayHealthTestResult(
                ConfigValid: true,
                EndpointReachable: true,
                HttpStatusCode: (int)resp.StatusCode,
                LatencyMs: sw.ElapsedMilliseconds,
                ValidationErrors: [],
                Summary: $"تنظیمات درگاه سپ معتبر است و سرور به آدرس sep.shaparak.ir متصل شد ({sw.ElapsedMilliseconds}ms).");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            sw.Stop();
            return new SepGatewayHealthTestResult(
                ConfigValid: true,
                EndpointReachable: false,
                HttpStatusCode: null,
                LatencyMs: sw.ElapsedMilliseconds,
                ValidationErrors: [],
                Summary: $"تنظیمات معتبر است اما اتصال شبکه به sep.shaparak.ir برقرار نشد: {ex.Message}");
        }
    }

    private async Task<SepVerifyApiResponse?> CallVerifyWithRetryAsync(
        string endpointUrl,
        string refNum,
        long terminalNumber,
        long? txnRandomSessionKey,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object>
        {
            ["RefNum"] = refNum,
            ["TerminalNumber"] = terminalNumber,
        };
        if (txnRandomSessionKey.HasValue)
        {
            body["TxnRandomSessionKey"] = txnRandomSessionKey.Value;
        }

        var json = JsonSerializer.Serialize(body, SepJsonOptions);

        for (var attempt = 1; attempt <= Math.Clamp(maxAttempts, 1, 5); attempt++)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, endpointUrl)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json"),
                };
                using var response = await _httpClient.SendAsync(req, cancellationToken);
                var raw = await response.Content.ReadAsStringAsync(cancellationToken);

                if ((int)response.StatusCode >= 500 && attempt < maxAttempts)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(400 * attempt), cancellationToken);
                    continue;
                }

                var parsed = JsonSerializer.Deserialize<SepVerifyApiResponse>(raw, SepJsonOptions);
                if (parsed is not null)
                {
                    // Per PDF page 20 note ب: NEVER retry when SEP explicitly returned a response (even negative ResultCode)
                    return parsed;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "SEP VerifyTransaction attempt {Attempt}/{Max} timed out for RefNum {RefNum}.", attempt, maxAttempts, refNum);
                if (attempt < maxAttempts)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt), cancellationToken);
                }
            }
        }

        return null;
    }

    private async Task<SepVerifyApiResponse?> CallReverseAsync(
        string endpointUrl,
        string refNum,
        long terminalNumber,
        CancellationToken cancellationToken)
    {
        try
        {
            var body = new Dictionary<string, object>
            {
                ["RefNum"] = refNum,
                ["TerminalNumber"] = terminalNumber,
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, endpointUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(body, SepJsonOptions), Encoding.UTF8, "application/json"),
            };
            using var response = await _httpClient.SendAsync(req, cancellationToken);
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonSerializer.Deserialize<SepVerifyApiResponse>(raw, SepJsonOptions);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "SEP ReverseTransaction failed for RefNum {RefNum}.", refNum);
            return null;
        }
    }

    private async Task FinalizeVerifiedOrderOrSplitAsync(PaymentTransaction tx, CancellationToken cancellationToken)
    {
        var order = await _dbContext.Orders
            .Include(o => o.Lines)
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == tx.OrderId, cancellationToken);

        if (order is null) return;

        if (tx.OrderPaymentId.HasValue && order.IsSplitBill)
        {
            var payment = order.Payments.FirstOrDefault(p => p.Id == tx.OrderPaymentId.Value);
            if (payment is not null)
            {
                await _paymentFinalizer.FinalizePaidSplitPaymentAsync(order, payment, tx.Rrn ?? tx.RefNum, cancellationToken);
            }
            return;
        }

        if (order.Status == OrderStatus.PendingPayment)
        {
            await _paymentFinalizer.FinalizePaidOrderAsync(order, cancellationToken);
        }
    }

    private async Task MarkOrderOrSplitPaymentFailedAsync(PaymentTransaction tx, CancellationToken cancellationToken)
    {
        var order = await _dbContext.Orders
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == tx.OrderId, cancellationToken);

        if (order is null) return;

        if (tx.OrderPaymentId.HasValue && order.IsSplitBill)
        {
            var payment = order.Payments.FirstOrDefault(p => p.Id == tx.OrderPaymentId.Value);
            if (payment is not null && payment.Status == OrderPaymentStatus.PendingPayment)
            {
                payment.MarkFailed();
            }
            return;
        }

        if (order.Status == OrderStatus.PendingPayment)
        {
            order.MarkFailed();
            await WalletService.RefundCancelledOrderAsync(_dbContext, order, cancellationToken);
        }
    }

    private string ResolvePublicOrigin(string? callbackUrl)
    {
        if (!string.IsNullOrWhiteSpace(callbackUrl) &&
            Uri.TryCreate(callbackUrl.Trim(), UriKind.Absolute, out var cbUri))
        {
            return cbUri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        }
        return _paymentOptions.PublicBaseUrl.TrimEnd('/');
    }

    private static string BuildUniqueResNum(string? trackingCode)
    {
        var prefix = string.IsNullOrWhiteSpace(trackingCode)
            ? "SG"
            : new string(trackingCode.Where(char.IsLetterOrDigit).ToArray());
        if (prefix.Length > 12) prefix = prefix[..12];
        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        return $"{prefix}-{suffix}";
    }

    private static string? ResolveResNumTag(string? template, Order order)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        var resolved = template
            .Replace("{TrackingCode}", order.TrackingCode ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{OrderId}", order.Id.ToString("N"), StringComparison.OrdinalIgnoreCase)
            .Replace("{CustomerName}", order.CustomerName ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{CustomerPhone}", order.CustomerPhone ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{Channel}", order.Channel.ToString(), StringComparison.OrdinalIgnoreCase)
            .Trim();
        if (string.IsNullOrWhiteSpace(resolved)) return null;
        return resolved.Length <= 50 ? resolved : resolved[..50];
    }

    private static string TruncateForLog(string? raw)
        => string.IsNullOrEmpty(raw) ? string.Empty : raw.Length <= 300 ? raw : raw[..300];

    private sealed class SepTokenApiResponse
    {
        public int Status { get; set; }
        public string? Token { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorDesc { get; set; }
    }

    private sealed class SepVerifyApiResponse
    {
        public SepVerifyDetail? TransactionDetail { get; set; }
        public int ResultCode { get; set; }
        public string? ResultDescription { get; set; }
        public bool Success { get; set; }
    }

    private sealed class SepVerifyDetail
    {
        public string? Rrn { get; set; }
        public string? RefNum { get; set; }
        public string? MaskedPan { get; set; }
        public string? HashedPan { get; set; }
        public long TerminalNumber { get; set; }

        /// <summary>SEP official JSON spelling is "OrginalAmount" (missing second 'i').</summary>
        [JsonPropertyName("OrginalAmount")]
        public long? OrginalAmount { get; set; }

        /// <summary>Fallback in case SEP ever corrects the spelling to "OriginalAmount".</summary>
        [JsonPropertyName("OriginalAmount")]
        public long? OriginalAmount { get; set; }

        public long? AffectiveAmount { get; set; }
        public string? StraceDate { get; set; }
        public string? StraceNo { get; set; }

        public long? ResolvedOriginalAmount => OrginalAmount ?? OriginalAmount;
    }
}
