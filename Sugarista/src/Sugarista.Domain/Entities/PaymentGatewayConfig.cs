using Sugarista.Domain.Common;

namespace Sugarista.Domain.Entities;

public enum PaymentGatewayProviderType
{
    Sandbox = 0,
    ZarinPal = 1,
    BehPardakht = 2,
    Saman = 3,
    Zibal = 4,
    Custom = 5,
}

public enum SandboxPaymentOutcome
{
    AskUser = 0,
    Success = 1,
    Failed = 2,
    Cancelled = 3,
}

/// <summary>
/// Configurable online payment gateway / payment method managed from Admin → Site Settings → روش‌های پرداخت.
/// Includes a built-in dedicated Sandbox gateway for safe end-to-end testing that can be toggled on/off anytime.
/// </summary>
public sealed class PaymentGatewayConfig : BaseAuditableEntity
{
    public string Key { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public PaymentGatewayProviderType ProviderType { get; private set; } = PaymentGatewayProviderType.Sandbox;
    public bool IsEnabled { get; private set; }
    public bool IsDefault { get; private set; }
    public bool IsSandbox { get; private set; }
    public string? MerchantId { get; private set; }
    public string? TerminalPassword { get; private set; }
    public string CallbackUrl { get; private set; } = "https://sugarista.ir/api/payments/callback";
    public SandboxPaymentOutcome SandboxDefaultOutcome { get; private set; } = SandboxPaymentOutcome.AskUser;
    public int SandboxDelayMs { get; private set; }
    public string? Description { get; private set; }
    public int DisplayOrder { get; private set; }
    public string? SettingsJson { get; private set; }

    private PaymentGatewayConfig()
    {
    }

    public static PaymentGatewayConfig Create(
        string key,
        string title,
        PaymentGatewayProviderType providerType,
        bool isEnabled,
        bool isDefault,
        bool isSandbox,
        string? merchantId,
        string? terminalPassword,
        string? callbackUrl,
        SandboxPaymentOutcome sandboxDefaultOutcome = SandboxPaymentOutcome.AskUser,
        int sandboxDelayMs = 0,
        string? description = null,
        int displayOrder = 0,
        string? settingsJson = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        return new PaymentGatewayConfig
        {
            Key = key.Trim().ToLowerInvariant(),
            Title = title.Trim(),
            ProviderType = providerType,
            IsEnabled = isEnabled,
            IsDefault = isDefault,
            IsSandbox = isSandbox || providerType == PaymentGatewayProviderType.Sandbox,
            MerchantId = string.IsNullOrWhiteSpace(merchantId) ? null : merchantId.Trim(),
            TerminalPassword = string.IsNullOrWhiteSpace(terminalPassword) ? null : terminalPassword.Trim(),
            CallbackUrl = string.IsNullOrWhiteSpace(callbackUrl)
                ? "https://sugarista.ir/api/payments/callback"
                : callbackUrl.Trim(),
            SandboxDefaultOutcome = sandboxDefaultOutcome,
            SandboxDelayMs = Math.Clamp(sandboxDelayMs, 0, 10_000),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            DisplayOrder = displayOrder,
            SettingsJson = string.IsNullOrWhiteSpace(settingsJson) ? null : settingsJson.Trim(),
        };
    }

    public static PaymentGatewayConfig CreateBuiltInSandbox() => Create(
        key: "sandbox",
        title: "درگاه تست اختصاصی (Sandbox)",
        providerType: PaymentGatewayProviderType.Sandbox,
        isEnabled: false,
        isDefault: false,
        isSandbox: true,
        merchantId: "SANDBOX-SUGARISTA-TEST",
        terminalPassword: null,
        callbackUrl: "https://sugarista.ir/api/payments/callback",
        sandboxDefaultOutcome: SandboxPaymentOutcome.AskUser,
        sandboxDelayMs: 400,
        description: "درگاه شبیه‌ساز اختصاصی برای تست کامل فرآیند سفارش، پرداخت و کال‌بک بدون تراکنش واقعی بانکی.",
        displayOrder: 0);

    public void Update(
        string title,
        PaymentGatewayProviderType providerType,
        bool isEnabled,
        bool isDefault,
        bool isSandbox,
        string? merchantId,
        string? terminalPassword,
        string? callbackUrl,
        SandboxPaymentOutcome sandboxDefaultOutcome,
        int sandboxDelayMs,
        string? description,
        int displayOrder,
        string? settingsJson = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        Title = title.Trim();
        ProviderType = providerType;
        IsEnabled = isEnabled;
        IsDefault = isDefault;
        IsSandbox = isSandbox || providerType == PaymentGatewayProviderType.Sandbox;
        MerchantId = string.IsNullOrWhiteSpace(merchantId) ? null : merchantId.Trim();
        if (terminalPassword is not null)
        {
            TerminalPassword = string.IsNullOrWhiteSpace(terminalPassword) ? null : terminalPassword.Trim();
        }
        CallbackUrl = string.IsNullOrWhiteSpace(callbackUrl)
            ? "https://sugarista.ir/api/payments/callback"
            : callbackUrl.Trim();
        SandboxDefaultOutcome = sandboxDefaultOutcome;
        SandboxDelayMs = Math.Clamp(sandboxDelayMs, 0, 10_000);
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        DisplayOrder = displayOrder;
        if (settingsJson is not null)
        {
            SettingsJson = string.IsNullOrWhiteSpace(settingsJson) ? null : settingsJson.Trim();
        }
    }

    public void SetSettingsJson(string? settingsJson)
        => SettingsJson = string.IsNullOrWhiteSpace(settingsJson) ? null : settingsJson.Trim();

    public void SetEnabled(bool enabled) => IsEnabled = enabled;

    public void SetDefault(bool isDefault) => IsDefault = isDefault;
}
