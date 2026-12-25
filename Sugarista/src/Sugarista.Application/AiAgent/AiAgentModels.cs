using System.Text.Json;
using Sugarista.Domain.Constants;

namespace Sugarista.Application.AiAgent;

public static class AiAgentProviders
{
    public const string Gemini = "gemini";
    public const string OpenAiCompatible = "openai_compatible";

    public const string DefaultGeminiBaseUrl = "https://generativelanguage.googleapis.com";
    public const string DefaultGeminiModel = "gemini-2.5-flash";

    public const string DefaultOpenAiBaseUrl = "https://openrouter.ai/api/v1";
    public const string DefaultOpenAiModel = "google/gemini-2.0-flash-exp:free";

    public static bool IsValid(string? provider) =>
        string.Equals(provider, Gemini, StringComparison.OrdinalIgnoreCase)
        || string.Equals(provider, OpenAiCompatible, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? provider) =>
        string.Equals(provider?.Trim(), OpenAiCompatible, StringComparison.OrdinalIgnoreCase)
            ? OpenAiCompatible
            : Gemini;
}

public sealed record AiAgentScopeDefinition(
    string Id,
    string SectionId,
    string SectionTitle,
    string Label,
    string Description,
    bool IsWrite,
    bool DefaultEnabled,
    IReadOnlyList<string> RequiredUserPermissions);

/// <summary>
/// Canonical catalog of every section/capability the AI Agent can ever access.
/// Write scopes and sensitive customer data default to OFF (safe-by-default)
/// and must be explicitly enabled by an admin with <c>admin.ai-agent.manage</c>.
/// </summary>
public static class AiAgentScopeCatalog
{
    public const string CategoriesRead = "categories.read";
    public const string CategoriesWrite = "categories.write";
    public const string MenuItemsRead = "menu-items.read";
    public const string MenuItemsWrite = "menu-items.write";
    public const string DiscountsRead = "discounts.read";
    public const string DiscountsWrite = "discounts.write";
    public const string AnalyticsRead = "analytics.read";
    public const string InventoryRead = "inventory.read";
    public const string CustomersRead = "customers.read";

    public static readonly IReadOnlyList<AiAgentScopeDefinition> All =
    [
        new(
            CategoriesRead,
            "categories",
            "دسته‌بندی‌های منو",
            "مشاهده دسته‌بندی‌ها",
            "ایجنت می‌تواند لیست دسته‌بندی‌ها و شناسه‌های آن‌ها را ببیند.",
            IsWrite: false,
            DefaultEnabled: true,
            RequiredUserPermissions: [AdminPermissions.Categories.View, AdminPermissions.MenuItems.View]),
        new(
            CategoriesWrite,
            "categories",
            "دسته‌بندی‌های منو",
            "ایجاد دسته‌بندی (نیازمند تأیید)",
            "ایجنت می‌تواند پیشنهاد ساخت دسته‌بندی جدید آماده کند؛ ثبت نهایی فقط با کلیک تأیید شما انجام می‌شود.",
            IsWrite: true,
            DefaultEnabled: false,
            RequiredUserPermissions: [AdminPermissions.Categories.Create]),
        new(
            MenuItemsRead,
            "menu-items",
            "آیتم‌های منو و محصولات",
            "جستجو و مشاهده محصولات",
            "ایجنت می‌تواند محصولات، قیمت‌ها، وضعیت فعال/غیرفعال و دسته‌بندی آن‌ها را بررسی کند.",
            IsWrite: false,
            DefaultEnabled: true,
            RequiredUserPermissions: [AdminPermissions.MenuItems.View]),
        new(
            MenuItemsWrite,
            "menu-items",
            "آیتم‌های منو و محصولات",
            "ساخت و ویرایش محصول (نیازمند تأیید)",
            "ایجنت می‌تواند محصول جدید تعریف کند یا قیمت/توضیحات/وضعیت محصول را تغییر دهد؛ هر تغییر فقط با تأیید صریح شما ذخیره می‌شود.",
            IsWrite: true,
            DefaultEnabled: false,
            RequiredUserPermissions: [AdminPermissions.MenuItems.Create, AdminPermissions.MenuItems.Update]),
        new(
            DiscountsRead,
            "discounts",
            "تخفیف‌ها و کدهای تخفیف",
            "مشاهده تخفیف‌ها",
            "ایجنت می‌تواند لیست تخفیف‌ها و کدهای فعال را مشاهده کند.",
            IsWrite: false,
            DefaultEnabled: true,
            RequiredUserPermissions: [AdminPermissions.Discounts.View]),
        new(
            DiscountsWrite,
            "discounts",
            "تخفیف‌ها و کدهای تخفیف",
            "ساخت کد تخفیف (نیازمند تأیید)",
            "ایجنت می‌تواند کد تخفیف جدید پیشنهاد دهد؛ ثبت نهایی فقط پس از تأیید شما انجام می‌شود.",
            IsWrite: true,
            DefaultEnabled: false,
            RequiredUserPermissions: [AdminPermissions.Discounts.Create]),
        new(
            AnalyticsRead,
            "analytics",
            "داشبورد و گزارش فروش",
            "خواندن آمار فروش و داشبورد",
            "ایجنت می‌تواند خلاصه فروش روزانه/هفتگی/ماهانه، پرفروش‌ترین‌ها و هشدارهای مدیریتی را بخواند.",
            IsWrite: false,
            DefaultEnabled: true,
            RequiredUserPermissions: [AdminPermissions.Dashboard.View]),
        new(
            InventoryRead,
            "inventory",
            "انبار و موجودی مواد اولیه",
            "بررسی موجودی و اقلام کم‌موجود",
            "ایجنت می‌تواند وضعیت انبارها و اقلام زیر حد هشدار را بررسی کند (فقط خواندنی).",
            IsWrite: false,
            DefaultEnabled: true,
            RequiredUserPermissions: [AdminPermissions.Inventory.View]),
        new(
            CustomersRead,
            "customers",
            "باشگاه مشتریان و بدهکاران",
            "جستجوی مشتریان و مانده بدهی",
            "ایجنت می‌تواند مشتریان و بدهکاران را جستجو کند (شماره موبایل بدون مجوز view-phone به‌صورت خودکار ستاره‌دار می‌شود).",
            IsWrite: false,
            DefaultEnabled: false,
            RequiredUserPermissions: [AdminPermissions.Customers.View]),
    ];

    public static readonly IReadOnlyDictionary<string, AiAgentScopeDefinition> ById =
        All.ToDictionary(scope => scope.Id, StringComparer.OrdinalIgnoreCase);

    public static Dictionary<string, bool> CreateDefaultMap() =>
        All.ToDictionary(scope => scope.Id, scope => scope.DefaultEnabled, StringComparer.OrdinalIgnoreCase);

    public static Dictionary<string, bool> MergeWithDefaults(IReadOnlyDictionary<string, bool>? overrides)
    {
        var map = CreateDefaultMap();
        if (overrides is null)
        {
            return map;
        }

        foreach (var (key, value) in overrides)
        {
            if (ById.ContainsKey(key))
            {
                map[ById[key].Id] = value;
            }
        }

        return map;
    }
}

/// <summary>
/// Runtime-decrypted settings held only on the server; NEVER serialized raw to API responses.
/// </summary>
public sealed record AiAgentRuntimeSettings
{
    public bool Enabled { get; init; } = true;
    public string Provider { get; init; } = AiAgentProviders.Gemini;
    public string Model { get; init; } = AiAgentProviders.DefaultGeminiModel;
    public string ApiKey { get; init; } = string.Empty;
    public string CustomBaseUrl { get; init; } = string.Empty;

    /// <summary>Momentary per-request proxy toggle — affects ONLY the AI Agent HttpClient.</summary>
    public bool ProxyEnabled { get; init; } = false;
    public string ProxyUrl { get; init; } = string.Empty;
    public string ProxyUsername { get; init; } = string.Empty;
    public string ProxyPassword { get; init; } = string.Empty;

    public int MaxToolSteps { get; init; } = 6;
    public int RequestTimeoutSeconds { get; init; } = 45;
    public Dictionary<string, bool> EnabledScopes { get; init; } = AiAgentScopeCatalog.CreateDefaultMap();
    public DateTimeOffset? UpdatedAtUtc { get; init; }
    public string? UpdatedBy { get; init; }
}

public sealed record AiAgentScopeStatusDto(
    string Id,
    string SectionId,
    string SectionTitle,
    string Label,
    string Description,
    bool IsWrite,
    bool PolicyEnabled,
    bool UserAllowed,
    bool EffectiveAllowed,
    IReadOnlyList<string> RequiredUserPermissions);

public sealed record AiAgentSettingsDto(
    bool Enabled,
    string Provider,
    string Model,
    bool HasApiKey,
    string MaskedApiKey,
    string CustomBaseUrl,
    string EffectiveBaseUrl,
    bool ProxyEnabled,
    string ProxyUrl,
    string ProxyUsername,
    bool HasProxyPassword,
    int MaxToolSteps,
    int RequestTimeoutSeconds,
    bool RequireWriteApproval,
    IReadOnlyList<AiAgentScopeStatusDto> Scopes,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedBy);

public sealed record AiAgentQuickStatusDto(
    bool Enabled,
    bool IsConfigured,
    string Provider,
    string Model,
    bool ProxyEnabled,
    bool HasProxyConfigured,
    bool UsingCustomBaseUrl,
    bool CanManage,
    bool CanViewLogs,
    int ActiveReadScopeCount,
    int ActiveWriteScopeCount,
    IReadOnlyList<AiAgentScopeStatusDto> Scopes);

public sealed record UpdateAiAgentSettingsRequest(
    bool? Enabled = null,
    string? Provider = null,
    string? Model = null,
    string? ApiKey = null,
    bool ClearApiKey = false,
    string? CustomBaseUrl = null,
    bool? ProxyEnabled = null,
    string? ProxyUrl = null,
    string? ProxyUsername = null,
    string? ProxyPassword = null,
    bool ClearProxyPassword = false,
    int? MaxToolSteps = null,
    int? RequestTimeoutSeconds = null,
    Dictionary<string, bool>? EnabledScopes = null);

public sealed record ToggleAiProxyRequest(bool ProxyEnabled);

public sealed record AiAgentConnectionTestResultDto(
    bool Success,
    string Message,
    string Provider,
    string Model,
    string EndpointHost,
    bool ProxyUsed,
    long ElapsedMs);

public sealed record AiAgentChatMessageInput(string Role, string Content);

public sealed record AiAgentChatRequest(
    string Message,
    IReadOnlyList<AiAgentChatMessageInput>? History = null);

public sealed record AiAgentToolTraceDto(
    string ToolName,
    string ScopeId,
    string Mode,
    bool Succeeded,
    string Summary);

public sealed record AiAgentPreviewFieldDto(string Label, string Value);

public sealed record AiAgentPendingProposalDto(
    Guid ProposalId,
    string ToolName,
    string ScopeId,
    string Title,
    string Summary,
    string TargetRoute,
    string Status,
    IReadOnlyList<AiAgentPreviewFieldDto> PreviewFields,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string? ExecutionMessage = null,
    Guid? CreatedEntityId = null);

public sealed record AiAgentChatResponseDto(
    string Reply,
    string Provider,
    string Model,
    bool ProxyUsed,
    IReadOnlyList<AiAgentToolTraceDto> ToolTraces,
    IReadOnlyList<AiAgentPendingProposalDto> PendingProposals);

public sealed record AiAgentProposalDecisionResultDto(
    Guid ProposalId,
    string Status,
    string Message,
    string TargetRoute,
    Guid? EntityId = null);

public sealed record AiAgentAuditEntryDto(
    Guid Id,
    DateTimeOffset TimestampUtc,
    string ActorUserId,
    string ActorName,
    string ActionType,
    string ToolName,
    string ScopeId,
    string Outcome,
    string Summary,
    bool ProxyUsed);

/// <summary>
/// Internal stored pending write proposal (never executed without explicit user confirmation).
/// </summary>
public sealed class AiAgentPendingProposalRecord
{
    public Guid ProposalId { get; init; } = Guid.NewGuid();
    public required string OwnerUserId { get; init; }
    public required string OwnerName { get; init; }
    public required string ToolName { get; init; }
    public required string ScopeId { get; init; }
    public required string RequiredPermission { get; init; }
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public required string TargetRoute { get; init; }
    public required IReadOnlyList<AiAgentPreviewFieldDto> PreviewFields { get; init; }
    public required string ArgumentsJson { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAtUtc { get; init; } = DateTimeOffset.UtcNow.AddMinutes(15);
    public string Status { get; set; } = "Pending"; // Pending | Executing | Executed | Rejected | Expired | Failed
    public string? ExecutionMessage { get; set; }
    public Guid? CreatedEntityId { get; set; }

    public AiAgentPendingProposalDto ToDto(DateTimeOffset nowUtc)
    {
        var effectiveStatus = Status == "Pending" && nowUtc >= ExpiresAtUtc ? "Expired" : Status;
        return new AiAgentPendingProposalDto(
            ProposalId,
            ToolName,
            ScopeId,
            Title,
            Summary,
            TargetRoute,
            effectiveStatus,
            PreviewFields,
            CreatedAtUtc,
            ExpiresAtUtc,
            ExecutionMessage,
            CreatedEntityId);
    }
}

public sealed record AiLlmToolSchema(
    string Name,
    string Description,
    string ScopeId,
    bool IsWrite,
    string RequiredPermission,
    JsonElement ParametersSchema);

public sealed record AiLlmToolCall(
    string CallId,
    string Name,
    string ArgumentsJson);

public sealed record AiLlmTurnMessage(
    string Role, // "user" | "assistant" | "tool"
    string? Text = null,
    IReadOnlyList<AiLlmToolCall>? ToolCalls = null,
    string? ToolCallId = null,
    string? ToolName = null);

public sealed record AiLlmCompletionResult(
    string? AssistantText,
    IReadOnlyList<AiLlmToolCall> ToolCalls,
    bool ProxyUsed,
    string EndpointHost);
