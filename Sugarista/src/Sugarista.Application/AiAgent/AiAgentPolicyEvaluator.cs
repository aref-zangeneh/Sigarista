using Sugarista.Application.Common.Interfaces;

namespace Sugarista.Application.AiAgent;

/// <summary>
/// Central security policy engine for the AI Agent.
/// Enforces the strict intersection:
///   Effective Access = AgentEnabled AND DynamicScopePolicy AND UserRbacPermission.
/// Neither the LLM nor a low-privilege user can bypass this boundary.
/// </summary>
public sealed class AiAgentPolicyEvaluator : IAiAgentPolicyEvaluator
{
    private static readonly HashSet<string> AllowedProxySchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "http",
        "https",
        "socks5",
        "socks5h",
        "socks4",
    };

    private static readonly HashSet<string> AllowedBaseUrlSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "http",
        "https",
    };

    public IReadOnlyList<AiAgentScopeStatusDto> EvaluateAllScopes(
        AiAgentRuntimeSettings settings,
        ICurrentUserService currentUser)
    {
        var mergedScopes = AiAgentScopeCatalog.MergeWithDefaults(settings.EnabledScopes);

        return AiAgentScopeCatalog.All
            .Select(scope =>
            {
                var policyEnabled = mergedScopes.TryGetValue(scope.Id, out var enabled) && enabled;
                var userAllowed = UserSatisfiesScopePermissions(currentUser, scope);
                var effective = settings.Enabled && policyEnabled && userAllowed;

                return new AiAgentScopeStatusDto(
                    Id: scope.Id,
                    SectionId: scope.SectionId,
                    SectionTitle: scope.SectionTitle,
                    Label: scope.Label,
                    Description: scope.Description,
                    IsWrite: scope.IsWrite,
                    PolicyEnabled: policyEnabled,
                    UserAllowed: userAllowed,
                    EffectiveAllowed: effective,
                    RequiredUserPermissions: scope.RequiredUserPermissions);
            })
            .ToList();
    }

    public (bool Allowed, string? DenialReason) EvaluateToolAccess(
        AiAgentRuntimeSettings settings,
        ICurrentUserService currentUser,
        string scopeId,
        string requiredPermission)
    {
        if (!currentUser.IsAuthenticated)
        {
            return (false, "ابتدا وارد حساب کاربری خود شوید.");
        }

        if (!settings.Enabled)
        {
            return (false, "ایجنت هوشمند در تنظیمات غیرفعال است.");
        }

        if (!AiAgentScopeCatalog.ById.TryGetValue(scopeId, out var scope))
        {
            return (false, $"حوزه دسترسی «{scopeId}» در سیستم تعریف نشده است.");
        }

        var mergedScopes = AiAgentScopeCatalog.MergeWithDefaults(settings.EnabledScopes);
        if (!mergedScopes.TryGetValue(scope.Id, out var policyEnabled) || !policyEnabled)
        {
            return (false, $"دسترسی ایجنت به بخش «{scope.SectionTitle} — {scope.Label}» توسط مدیر غیرفعال شده است.");
        }

        if (!currentUser.IsSuperAdmin && !currentUser.HasPermission(requiredPermission))
        {
            return (false, $"حساب کاربری شما مجوز لازم ({requiredPermission}) برای انجام این عملیات را ندارد.");
        }

        return (true, null);
    }

    public IReadOnlyList<AiLlmToolSchema> FilterAllowedTools(
        AiAgentRuntimeSettings settings,
        ICurrentUserService currentUser,
        IEnumerable<AiLlmToolSchema> allTools)
    {
        if (!settings.Enabled || !currentUser.IsAuthenticated)
        {
            return Array.Empty<AiLlmToolSchema>();
        }

        return allTools
            .Where(tool => EvaluateToolAccess(settings, currentUser, tool.ScopeId, tool.RequiredPermission).Allowed)
            .ToList();
    }

    public (bool Valid, string? ErrorMessage) ValidateProxyUrl(string? proxyUrl)
    {
        var trimmed = (proxyUrl ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return (true, null);
        }

        if (trimmed.StartsWith("hysteria://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("hysteria2://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("hy2://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("vless://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("vmess://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("trojan://", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "پروتکل خام VPN (مثل hysteria2://) مستقیماً قابل استفاده نیست. کلاینت hysteria/sing-box را در حالت SOCKS5 محلی اجرا کنید و آدرس socks5://127.0.0.1:10808 (یا http://...) را وارد کنید.");
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return (false, "فرمت آدرس پراکسی نامعتبر است. مثال معتبر: socks5://127.0.0.1:10808 یا http://127.0.0.1:10809");
        }

        if (!AllowedProxySchemes.Contains(uri.Scheme))
        {
            return (false, $"پروتکل «{uri.Scheme}» برای پراکسی پشتیبانی نمی‌شود. فقط socks5، socks5h، socks4، http یا https مجاز است.");
        }

        if (string.IsNullOrWhiteSpace(uri.Host) || uri.Port <= 0)
        {
            return (false, "آدرس پراکسی باید شامل هاست و شماره پورت معتبر باشد (مثال: socks5://127.0.0.1:10808).");
        }

        return (true, null);
    }

    public (bool Valid, string? ErrorMessage) ValidateCustomBaseUrl(string? baseUrl)
    {
        var trimmed = (baseUrl ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return (true, null);
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || !AllowedBaseUrlSchemes.Contains(uri.Scheme)
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            return (false, "آدرس BaseUrl نامعتبر است. باید با https:// یا http:// شروع شود.");
        }

        return (true, null);
    }

    public string ResolveEffectiveBaseUrl(AiAgentRuntimeSettings settings)
    {
        var custom = (settings.CustomBaseUrl ?? string.Empty).Trim().TrimEnd('/');
        if (!string.IsNullOrEmpty(custom))
        {
            return custom;
        }

        return AiAgentProviders.Normalize(settings.Provider) == AiAgentProviders.OpenAiCompatible
            ? AiAgentProviders.DefaultOpenAiBaseUrl
            : AiAgentProviders.DefaultGeminiBaseUrl;
    }

    private static bool UserSatisfiesScopePermissions(
        ICurrentUserService currentUser,
        AiAgentScopeDefinition scope)
    {
        if (!currentUser.IsAuthenticated)
        {
            return false;
        }

        if (currentUser.IsSuperAdmin)
        {
            return true;
        }

        // A scope with multiple listed permissions (e.g. menu-items.write allows create OR update)
        // is visible if the user holds at least one; individual tools still enforce their exact permission.
        return scope.RequiredUserPermissions.Any(currentUser.HasPermission);
    }
}
