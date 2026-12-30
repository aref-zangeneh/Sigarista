using Sugarista.Domain.Common;

namespace Sugarista.Domain.Entities;

public enum PaymentTransactionStatus
{
    Initiated = 0,
    TokenIssued = 1,
    CallbackReceived = 2,
    Verified = 3,
    Failed = 4,
    Cancelled = 5,
    Reversed = 6,
    DoubleSpendBlocked = 7,
    AmountMismatchReversed = 8,
}

/// <summary>
/// Full audit and anti-double-spending ledger for online payment gateway
/// transactions (SEP / Saman Electronic Payment and any other PSP).
/// Enforces a unique filtered index on <see cref="RefNum"/> at the database
/// level so a digital receipt can never be replayed across two orders.
/// </summary>
public sealed class PaymentTransaction : BaseAuditableEntity
{
    public Guid? GatewayConfigId { get; private set; }
    public PaymentGatewayProviderType ProviderType { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid? OrderPaymentId { get; private set; }
    public string? TrackingCode { get; private set; }

    /// <summary>Merchant reservation number (ResNum) — unique per transaction attempt.</summary>
    public string ResNum { get; private set; } = string.Empty;

    /// <summary>Gateway payment token returned by SEP Token API.</summary>
    public string? Token { get; private set; }

    /// <summary>Resolved payment page URL (classic SEP or Neo-PG X-IPG-Url).</summary>
    public string? TargetPaymentUrl { get; private set; }

    /// <summary>"PostForm" or "GetSendToken".</summary>
    public string RedirectMethod { get; private set; } = "PostForm";

    /// <summary>Whether SEP was instructed to send callback params via GET querystring.</summary>
    public bool GetMethodCallback { get; private set; }

    /// <summary>Order payable amount in Toman.</summary>
    public decimal AmountToman { get; private set; }

    /// <summary>Exact integer amount sent to SEP in Rials (without Wage).</summary>
    public long AmountRials { get; private set; }

    /// <summary>Optional SEP Wage amount in Rials.</summary>
    public long WageRials { get; private set; }

    /// <summary>Optional cryptographic random session key verified with SEP VerifyTransaction.</summary>
    public long? TxnRandomSessionKey { get; private set; }

    public string? CellNumber { get; private set; }
    public string? TerminalNumber { get; private set; }

    public PaymentTransactionStatus Status { get; private set; } = PaymentTransactionStatus.Initiated;

    /// <summary>SEP unique digital receipt (max 50 chars). Indexed uniquely to block double spending.</summary>
    public string? RefNum { get; private set; }

    public string? Rrn { get; private set; }
    public string? TraceNo { get; private set; }
    public string? State { get; private set; }
    public int? StateCode { get; private set; }
    public string? MaskedPan { get; private set; }
    public string? HashedPan { get; private set; }

    public long? VerifiedAmountRials { get; private set; }
    public long? AffectiveAmountRials { get; private set; }
    public int? VerifyResultCode { get; private set; }
    public string? VerifyResultDescription { get; private set; }
    public string? ErrorMessage { get; private set; }

    public DateTimeOffset? TokenExpiresAt { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }
    public DateTimeOffset? ReversedAt { get; private set; }
    public int? ReverseResultCode { get; private set; }
    public string? ReverseResultDescription { get; private set; }

    /// <summary>Optional JSON snapshot of settlement IBAN splits and ResNum1..4 tags.</summary>
    public string? MetaJson { get; private set; }

    private PaymentTransaction()
    {
    }

    public static PaymentTransaction CreateInitiated(
        Guid? gatewayConfigId,
        PaymentGatewayProviderType providerType,
        Guid orderId,
        Guid? orderPaymentId,
        string? trackingCode,
        string resNum,
        decimal amountToman,
        long amountRials,
        long wageRials,
        string? terminalNumber,
        string redirectMethod,
        bool getMethodCallback,
        long? txnRandomSessionKey,
        string? cellNumber,
        string? metaJson = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resNum);

        return new PaymentTransaction
        {
            GatewayConfigId = gatewayConfigId,
            ProviderType = providerType,
            OrderId = orderId,
            OrderPaymentId = orderPaymentId,
            TrackingCode = string.IsNullOrWhiteSpace(trackingCode) ? null : trackingCode.Trim(),
            ResNum = resNum.Trim(),
            AmountToman = amountToman,
            AmountRials = amountRials,
            WageRials = Math.Max(0, wageRials),
            TerminalNumber = string.IsNullOrWhiteSpace(terminalNumber) ? null : terminalNumber.Trim(),
            RedirectMethod = string.IsNullOrWhiteSpace(redirectMethod) ? "PostForm" : redirectMethod.Trim(),
            GetMethodCallback = getMethodCallback,
            TxnRandomSessionKey = txnRandomSessionKey,
            CellNumber = string.IsNullOrWhiteSpace(cellNumber) ? null : cellNumber.Trim(),
            MetaJson = string.IsNullOrWhiteSpace(metaJson) ? null : metaJson.Trim(),
            Status = PaymentTransactionStatus.Initiated,
        };
    }

    public void MarkTokenIssued(string token, string targetPaymentUrl, int expiryMinutes)
    {
        Token = token.Trim();
        TargetPaymentUrl = targetPaymentUrl.Trim();
        TokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(expiryMinutes, 20, 3600));
        Status = PaymentTransactionStatus.TokenIssued;
    }

    public void RecordCallback(
        string? refNum,
        string? state,
        int? stateCode,
        string? rrn,
        string? traceNo,
        string? maskedPan,
        string? hashedPan,
        string? terminalNumber)
    {
        if (!string.IsNullOrWhiteSpace(refNum)) RefNum = refNum.Trim();
        State = string.IsNullOrWhiteSpace(state) ? null : state.Trim();
        StateCode = stateCode;
        if (!string.IsNullOrWhiteSpace(rrn)) Rrn = rrn.Trim();
        if (!string.IsNullOrWhiteSpace(traceNo)) TraceNo = traceNo.Trim();
        if (!string.IsNullOrWhiteSpace(maskedPan)) MaskedPan = maskedPan.Trim();
        if (!string.IsNullOrWhiteSpace(hashedPan)) HashedPan = hashedPan.Trim();
        if (!string.IsNullOrWhiteSpace(terminalNumber)) TerminalNumber = terminalNumber.Trim();
        if (Status is PaymentTransactionStatus.Initiated or PaymentTransactionStatus.TokenIssued)
        {
            Status = PaymentTransactionStatus.CallbackReceived;
        }
    }

    public void MarkVerified(
        int resultCode,
        string? resultDescription,
        long? verifiedAmountRials,
        long? affectiveAmountRials,
        string? rrn,
        string? traceNo,
        string? maskedPan,
        string? hashedPan)
    {
        VerifyResultCode = resultCode;
        VerifyResultDescription = Truncate(resultDescription, 400);
        VerifiedAmountRials = verifiedAmountRials;
        AffectiveAmountRials = affectiveAmountRials;
        if (!string.IsNullOrWhiteSpace(rrn)) Rrn = rrn.Trim();
        if (!string.IsNullOrWhiteSpace(traceNo)) TraceNo = traceNo.Trim();
        if (!string.IsNullOrWhiteSpace(maskedPan)) MaskedPan = maskedPan.Trim();
        if (!string.IsNullOrWhiteSpace(hashedPan)) HashedPan = hashedPan.Trim();
        VerifiedAt = DateTimeOffset.UtcNow;
        ErrorMessage = null;
        Status = PaymentTransactionStatus.Verified;
    }

    public void MarkFailed(string? errorMessage, int? verifyResultCode = null, string? verifyDescription = null)
    {
        ErrorMessage = Truncate(errorMessage, 500);
        if (verifyResultCode.HasValue) VerifyResultCode = verifyResultCode;
        if (!string.IsNullOrWhiteSpace(verifyDescription)) VerifyResultDescription = Truncate(verifyDescription, 400);
        Status = PaymentTransactionStatus.Failed;
    }

    public void MarkCancelled(string? reason = null)
    {
        ErrorMessage = Truncate(reason ?? "کاربر از ادامه پرداخت انصراف داد.", 500);
        Status = PaymentTransactionStatus.Cancelled;
    }

    public void MarkDoubleSpendBlocked(string attemptedRefNum)
    {
        // Do NOT store attemptedRefNum in RefNum (unique index); log it in ErrorMessage.
        ErrorMessage = Truncate($"تلاش مشکوک برای استفاده مجدد از رسید دیجیتالی (Double Spending): {attemptedRefNum}", 500);
        Status = PaymentTransactionStatus.DoubleSpendBlocked;
    }

    public void MarkAmountMismatchReversed(long expectedRials, long actualRials, int? reverseCode, string? reverseDesc)
    {
        VerifiedAmountRials = actualRials;
        ReverseResultCode = reverseCode;
        ReverseResultDescription = Truncate(reverseDesc, 400);
        ReversedAt = DateTimeOffset.UtcNow;
        ErrorMessage = Truncate($"مغایرت مبلغ تراکنش (انتظار: {expectedRials} ریال، تاییدشده: {actualRials} ریال). درخواست برگشت وجه ثبت شد.", 500);
        Status = PaymentTransactionStatus.AmountMismatchReversed;
    }

    public void MarkReversed(int resultCode, string? resultDescription)
    {
        ReverseResultCode = resultCode;
        ReverseResultDescription = Truncate(resultDescription, 400);
        ReversedAt = DateTimeOffset.UtcNow;
        Status = PaymentTransactionStatus.Reversed;
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
