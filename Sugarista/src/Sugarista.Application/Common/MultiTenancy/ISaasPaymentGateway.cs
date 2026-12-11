namespace Sugarista.Application.Common.MultiTenancy;

public sealed class SaasBillingOptions
{
    public const string SectionName = "SaasBilling";

    /// <summary>
    /// Payment gateway provider for SaaS subscription upgrades: <c>Mock</c> or <c>Zarinpal</c>.
    /// </summary>
    public string Provider { get; set; } = "Mock";

    /// <summary>
    /// Zarinpal 36-character merchant UUID (required when <see cref="Provider"/> is <c>Zarinpal</c>).
    /// </summary>
    public string? ZarinpalMerchantId { get; set; }

    /// <summary>
    /// When true, uses Zarinpal sandbox endpoints instead of live production gateway.
    /// </summary>
    public bool ZarinpalSandbox { get; set; }
}

public sealed record SaasPaymentInitResult(
    bool Success,
    string GatewayName,
    string? Authority,
    string? PaymentUrl,
    string? ErrorMessage);

public sealed record SaasPaymentVerifyResult(
    bool Verified,
    string? RefId,
    string? ErrorMessage);

/// <summary>
/// Payment gateway abstraction exclusively for SaaS tenant subscription upgrades.
/// Supports instant Mock testing and live Zarinpal v4 verification.
/// </summary>
public interface ISaasPaymentGateway
{
    Task<SaasPaymentInitResult> InitiatePaymentAsync(
        long amountToman,
        string description,
        string callbackUrl,
        string? mobile,
        CancellationToken cancellationToken = default);

    Task<SaasPaymentVerifyResult> VerifyPaymentAsync(
        string authority,
        long expectedAmountToman,
        CancellationToken cancellationToken = default);
}
