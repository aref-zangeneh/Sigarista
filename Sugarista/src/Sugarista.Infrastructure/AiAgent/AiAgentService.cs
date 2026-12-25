using System.Globalization;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Sugarista.Application.AiAgent;
using Sugarista.Application.Analytics.Queries.GetAdminDashboard;
using Sugarista.Application.Categories.Commands.UpsertCategory;
using Sugarista.Application.Categories.Queries.GetAdminCategoryOptions;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Queries.GetAdminCustomers;
using Sugarista.Application.Discounts.Commands.UpsertDiscount;
using Sugarista.Application.Discounts.Queries.GetAdminDiscounts;
using Sugarista.Application.Inventory.Queries.GetInventoryStatus;
using Sugarista.Application.MenuItems.Commands.UpsertMenuItem;
using Sugarista.Application.MenuItems.Queries.GetAdminMenuItems;
using Sugarista.Domain.Common;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Infrastructure.AiAgent;

/// <summary>
/// Orchestrates the Sugarista AI Agent with strict multi-layer security:
/// 1. Global kill switch + dynamic per-section scope policy controlled by Admin.
/// 2. Strict intersection with the logged-in user's RBAC permissions.
/// 3. Mandatory Human-in-the-Loop approval for ALL write operations (zero autonomous DB mutations).
/// 4. Complete audit trail recorded for reads, proposals, approvals, rejections, and blocked calls.
/// </summary>
public sealed class AiAgentService : IAiAgentService
{
    private const string DefaultAccent = "linear-gradient(135deg, #5b3425, #8a5339)";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly IReadOnlyList<AiLlmToolSchema> AllTools = BuildToolCatalog();
    private static readonly IReadOnlyDictionary<string, AiLlmToolSchema> ToolsByName =
        AllTools.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

    private readonly IAiAgentSettingsStore _settingsStore;
    private readonly IAiAgentActionStore _actionStore;
    private readonly IAiAgentAuditStore _auditStore;
    private readonly IAiAgentPolicyEvaluator _policyEvaluator;
    private readonly IAiAgentLlmClient _llmClient;
    private readonly ISender _mediator;
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTime _dateTime;
    private readonly ILogger<AiAgentService> _logger;

    public AiAgentService(
        IAiAgentSettingsStore settingsStore,
        IAiAgentActionStore actionStore,
        IAiAgentAuditStore auditStore,
        IAiAgentPolicyEvaluator policyEvaluator,
        IAiAgentLlmClient llmClient,
        ISender mediator,
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IDateTime dateTime,
        ILogger<AiAgentService> logger)
    {
        _settingsStore = settingsStore;
        _actionStore = actionStore;
        _auditStore = auditStore;
        _policyEvaluator = policyEvaluator;
        _llmClient = llmClient;
        _mediator = mediator;
        _dbContext = dbContext;
        _currentUser = currentUser;
        _dateTime = dateTime;
        _logger = logger;
    }

    public async Task<AiAgentQuickStatusDto> GetQuickStatusAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _settingsStore.GetAsync(cancellationToken);
        var scopes = _policyEvaluator.EvaluateAllScopes(settings, _currentUser);
        var effectiveBaseUrl = _policyEvaluator.ResolveEffectiveBaseUrl(settings);
        var isConfigured = !string.IsNullOrWhiteSpace(settings.ApiKey) || IsLocalEndpoint(effectiveBaseUrl);

        return new AiAgentQuickStatusDto(
            Enabled: settings.Enabled,
            IsConfigured: isConfigured,
            Provider: settings.Provider,
            Model: settings.Model,
            ProxyEnabled: settings.ProxyEnabled,
            HasProxyConfigured: !string.IsNullOrWhiteSpace(settings.ProxyUrl),
            UsingCustomBaseUrl: !string.IsNullOrWhiteSpace(settings.CustomBaseUrl),
            CanManage: _currentUser.IsSuperAdmin || _currentUser.HasPermission(AdminPermissions.AiAgent.Manage),
            CanViewLogs: _currentUser.IsSuperAdmin
                || _currentUser.HasPermission(AdminPermissions.AiAgent.ViewLogs)
                || _currentUser.HasPermission(AdminPermissions.AiAgent.Manage),
            ActiveReadScopeCount: scopes.Count(s => !s.IsWrite && s.EffectiveAllowed),
            ActiveWriteScopeCount: scopes.Count(s => s.IsWrite && s.EffectiveAllowed),
            Scopes: scopes);
    }

    public async Task<AiAgentSettingsDto> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _settingsStore.GetAsync(cancellationToken);
        return ToSettingsDto(settings);
    }

    public async Task<AiAgentSettingsDto> UpdateSettingsAsync(
        UpdateAiAgentSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        var current = await _settingsStore.GetAsync(cancellationToken);

        var nextProvider = request.Provider is not null
            ? (AiAgentProviders.IsValid(request.Provider)
                ? AiAgentProviders.Normalize(request.Provider)
                : throw new DomainException("ارائه‌دهنده انتخاب‌شده معتبر نیست (فقط gemini یا openai_compatible)."))
            : current.Provider;

        var nextBaseUrl = request.CustomBaseUrl is not null
            ? request.CustomBaseUrl.Trim()
            : current.CustomBaseUrl;
        var (baseValid, baseErr) = _policyEvaluator.ValidateCustomBaseUrl(nextBaseUrl);
        if (!baseValid)
        {
            throw new DomainException(baseErr!);
        }

        var nextProxyUrl = request.ProxyUrl is not null
            ? request.ProxyUrl.Trim()
            : current.ProxyUrl;
        var (proxyValid, proxyErr) = _policyEvaluator.ValidateProxyUrl(nextProxyUrl);
        if (!proxyValid)
        {
            throw new DomainException(proxyErr!);
        }

        var nextProxyEnabled = request.ProxyEnabled ?? current.ProxyEnabled;
        if (nextProxyEnabled && string.IsNullOrWhiteSpace(nextProxyUrl))
        {
            throw new DomainException("برای روشن کردن پراکسی لحظه‌ای، ابتدا آدرس پراکسی (مثلاً socks5://127.0.0.1:10808) را وارد کنید.");
        }

        var nextApiKey = current.ApiKey;
        if (request.ClearApiKey)
        {
            nextApiKey = string.Empty;
        }
        else if (!string.IsNullOrWhiteSpace(request.ApiKey))
        {
            var trimmedKey = request.ApiKey.Trim();
            if (trimmedKey.Length > 512)
            {
                throw new DomainException("کلید API واردشده بیش از حد طولانی است.");
            }
            nextApiKey = trimmedKey;
        }

        var nextProxyPassword = current.ProxyPassword;
        if (request.ClearProxyPassword)
        {
            nextProxyPassword = string.Empty;
        }
        else if (!string.IsNullOrWhiteSpace(request.ProxyPassword))
        {
            nextProxyPassword = request.ProxyPassword.Trim();
        }

        var nextScopes = request.EnabledScopes is not null
            ? AiAgentScopeCatalog.MergeWithDefaults(request.EnabledScopes)
            : current.EnabledScopes;

        var actor = ResolveActorName();
        var updated = await _settingsStore.SaveAsync(
            current with
            {
                Enabled = request.Enabled ?? current.Enabled,
                Provider = nextProvider,
                Model = !string.IsNullOrWhiteSpace(request.Model) ? request.Model.Trim() : current.Model,
                ApiKey = nextApiKey,
                CustomBaseUrl = nextBaseUrl,
                ProxyEnabled = nextProxyEnabled,
                ProxyUrl = nextProxyUrl,
                ProxyUsername = request.ProxyUsername is not null ? request.ProxyUsername.Trim() : current.ProxyUsername,
                ProxyPassword = nextProxyPassword,
                MaxToolSteps = request.MaxToolSteps.HasValue ? Math.Clamp(request.MaxToolSteps.Value, 1, 12) : current.MaxToolSteps,
                RequestTimeoutSeconds = request.RequestTimeoutSeconds.HasValue
                    ? Math.Clamp(request.RequestTimeoutSeconds.Value, 10, 120)
                    : current.RequestTimeoutSeconds,
                EnabledScopes = nextScopes,
                UpdatedAtUtc = _dateTime.UtcNow,
                UpdatedBy = actor,
            },
            cancellationToken);

        RecordAudit(
            actionType: "settings_updated",
            toolName: "settings",
            scopeId: "system",
            outcome: "Success",
            summary: $"تنظیمات ایجنت بروزرسانی شد (فعال: {(updated.Enabled ? "بله" : "خیر")}، مدل: {updated.Model}، پراکسی: {(updated.ProxyEnabled ? "روشن" : "خاموش")})",
            proxyUsed: updated.ProxyEnabled);

        return ToSettingsDto(updated);
    }

    public async Task<AiAgentSettingsDto> ToggleProxyAsync(
        bool proxyEnabled,
        CancellationToken cancellationToken = default)
    {
        var current = await _settingsStore.GetAsync(cancellationToken);
        if (proxyEnabled && string.IsNullOrWhiteSpace(current.ProxyUrl))
        {
            throw new DomainException("ابتدا در تب «تنظیمات اتصال و پراکسی» آدرس پراکسی (مثل socks5://127.0.0.1:10808) را ثبت کنید.");
        }

        var updated = await _settingsStore.SaveAsync(
            current with
            {
                ProxyEnabled = proxyEnabled,
                UpdatedAtUtc = _dateTime.UtcNow,
                UpdatedBy = ResolveActorName(),
            },
            cancellationToken);

        RecordAudit(
            actionType: "proxy_toggled",
            toolName: "proxy",
            scopeId: "system",
            outcome: "Success",
            summary: proxyEnabled
                ? $"پراکسی لحظه‌ای هوش مصنوعی روشن شد ({updated.ProxyUrl})."
                : "پراکسی لحظه‌ای هوش مصنوعی خاموش شد.",
            proxyUsed: proxyEnabled);

        return ToSettingsDto(updated);
    }

    public async Task<AiAgentConnectionTestResultDto> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _settingsStore.GetAsync(cancellationToken);
        var result = await _llmClient.TestConnectionAsync(settings, cancellationToken);

        RecordAudit(
            actionType: "connection_test",
            toolName: "test_connection",
            scopeId: "system",
            outcome: result.Success ? "Success" : "Failed",
            summary: result.Message,
            proxyUsed: result.ProxyUsed);

        return result;
    }

    public async Task<AiAgentChatResponseDto> ChatAsync(
        AiAgentChatRequest request,
        CancellationToken cancellationToken = default)
    {
        var userMessage = (request.Message ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(userMessage))
        {
            throw new DomainException("پیام نمی‌تواند خالی باشد.");
        }

        if (userMessage.Length > 4000)
        {
            throw new DomainException("طول پیام بیش از حد مجاز (۴۰۰۰ کاراکتر) است.");
        }

        var settings = await _settingsStore.GetAsync(cancellationToken);
        if (!settings.Enabled)
        {
            throw new DomainException("ایجنت هوشمند در حال حاضر غیرفعال شده است. مدیر سیستم می‌تواند آن را از تب «دسترسی‌های ایجنت» فعال کند.");
        }

        var allowedTools = _policyEvaluator.FilterAllowedTools(settings, _currentUser, AllTools);
        var scopeStatuses = _policyEvaluator.EvaluateAllScopes(settings, _currentUser);
        var systemPrompt = BuildSystemPrompt(scopeStatuses, allowedTools);

        var conversation = new List<AiLlmTurnMessage>();
        if (request.History is { Count: > 0 })
        {
            foreach (var item in request.History.TakeLast(12))
            {
                var role = string.Equals(item.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user";
                var text = (item.Content ?? string.Empty).Trim();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    conversation.Add(new AiLlmTurnMessage(role, text.Length > 2000 ? text[..2000] : text));
                }
            }
        }

        conversation.Add(new AiLlmTurnMessage("user", userMessage));

        var toolTraces = new List<AiAgentToolTraceDto>();
        var stagedProposals = new List<AiAgentPendingProposalDto>();
        var maxSteps = Math.Clamp(settings.MaxToolSteps, 1, 12);
        var lastProxyUsed = settings.ProxyEnabled && !string.IsNullOrWhiteSpace(settings.ProxyUrl);
        string? finalReply = null;

        for (var step = 0; step <= maxSteps; step++)
        {
            // On the final budget step, force a text summary without offering more tool calls.
            var toolsForStep = step == maxSteps ? Array.Empty<AiLlmToolSchema>() : allowedTools;

            var completion = await _llmClient.CompleteAsync(
                settings,
                systemPrompt,
                conversation,
                toolsForStep,
                cancellationToken);

            lastProxyUsed = completion.ProxyUsed;

            if (completion.ToolCalls.Count == 0)
            {
                finalReply = completion.AssistantText;
                break;
            }

            conversation.Add(new AiLlmTurnMessage("assistant", completion.AssistantText, completion.ToolCalls));

            foreach (var call in completion.ToolCalls)
            {
                var (toolResultJson, trace, staged) = await ExecuteOrStageToolCallAsync(
                    settings,
                    call,
                    lastProxyUsed,
                    cancellationToken);

                toolTraces.Add(trace);
                if (staged is not null)
                {
                    stagedProposals.Add(staged);
                }

                conversation.Add(new AiLlmTurnMessage(
                    Role: "tool",
                    Text: toolResultJson,
                    ToolCallId: call.CallId,
                    ToolName: call.Name));
            }
        }

        if (string.IsNullOrWhiteSpace(finalReply))
        {
            finalReply = stagedProposals.Count > 0
                ? "پیشنهادهای زیر آماده شدند. لطفاً جزئیات را بررسی کرده و در صورت تأیید، روی دکمه «تأیید و ثبت نهایی» کلیک کنید."
                : "درخواست شما پردازش شد.";
        }

        return new AiAgentChatResponseDto(
            Reply: finalReply,
            Provider: settings.Provider,
            Model: settings.Model,
            ProxyUsed: lastProxyUsed,
            ToolTraces: toolTraces,
            PendingProposals: stagedProposals);
    }

    public Task<IReadOnlyList<AiAgentPendingProposalDto>> ListPendingProposalsAsync(
        CancellationToken cancellationToken = default)
    {
        var userId = RequireCurrentUserId();
        var now = _dateTime.UtcNow;
        IReadOnlyList<AiAgentPendingProposalDto> list = _actionStore
            .ListForUser(userId, now)
            .Select(p => p.ToDto(now))
            .ToList();
        return Task.FromResult(list);
    }

    public async Task<AiAgentProposalDecisionResultDto> ApproveProposalAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireCurrentUserId();
        var settings = await _settingsStore.GetAsync(cancellationToken);
        var now = _dateTime.UtcNow;

        var (acquired, errorMessage, proposal) = _actionStore.TryBeginExecution(proposalId, userId, now);
        if (!acquired || proposal is null)
        {
            RecordAudit(
                actionType: "proposal_approve_denied",
                toolName: proposal?.ToolName ?? "unknown",
                scopeId: proposal?.ScopeId ?? "unknown",
                outcome: "Blocked",
                summary: errorMessage ?? "تأیید پیشنهاد ممکن نیست.",
                proxyUsed: false);
            throw new DomainException(errorMessage ?? "پیشنهاد قابل تأیید نیست.");
        }

        // Re-verify BOTH dynamic agent scope policy AND live user RBAC permission at execution time!
        var (allowed, denialReason) = _policyEvaluator.EvaluateToolAccess(
            settings,
            _currentUser,
            proposal.ScopeId,
            proposal.RequiredPermission);

        if (!allowed)
        {
            _actionStore.CompleteExecution(proposalId, succeeded: false, denialReason ?? "دسترسی لغو شده است.");
            RecordAudit(
                actionType: "proposal_blocked",
                toolName: proposal.ToolName,
                scopeId: proposal.ScopeId,
                outcome: "Blocked",
                summary: denialReason ?? "دسترسی در زمان تأیید رد شد.",
                proxyUsed: false);
            throw new DomainException(denialReason ?? "دسترسی لازم برای اجرای این عملیات وجود ندارد.");
        }

        try
        {
            var (entityId, successMsg) = await ExecuteApprovedProposalAsync(proposal, cancellationToken);
            _actionStore.CompleteExecution(proposalId, succeeded: true, successMsg, entityId);

            RecordAudit(
                actionType: "proposal_executed",
                toolName: proposal.ToolName,
                scopeId: proposal.ScopeId,
                outcome: "Approved",
                summary: $"{proposal.Title} — {successMsg}",
                proxyUsed: false);

            return new AiAgentProposalDecisionResultDto(
                ProposalId: proposal.ProposalId,
                Status: "Executed",
                Message: successMsg,
                TargetRoute: proposal.TargetRoute,
                EntityId: entityId);
        }
        catch (Exception ex)
        {
            var readable = ex is DomainException or InvalidOperationException or KeyNotFoundException
                ? ex.Message
                : $"خطا در اجرای عملیات: {ex.Message}";
            _actionStore.CompleteExecution(proposalId, succeeded: false, readable);

            RecordAudit(
                actionType: "proposal_failed",
                toolName: proposal.ToolName,
                scopeId: proposal.ScopeId,
                outcome: "Failed",
                summary: $"{proposal.Title} — {readable}",
                proxyUsed: false);

            throw new DomainException(readable);
        }
    }

    public Task<AiAgentProposalDecisionResultDto> RejectProposalAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireCurrentUserId();
        var (rejected, errorMessage, proposal) = _actionStore.TryReject(proposalId, userId, _dateTime.UtcNow);
        if (!rejected || proposal is null)
        {
            throw new DomainException(errorMessage ?? "پیشنهاد قابل رد کردن نیست.");
        }

        RecordAudit(
            actionType: "proposal_rejected",
            toolName: proposal.ToolName,
            scopeId: proposal.ScopeId,
            outcome: "Rejected",
            summary: $"پیشنهاد «{proposal.Title}» توسط کاربر رد شد.",
            proxyUsed: false);

        return Task.FromResult(new AiAgentProposalDecisionResultDto(
            ProposalId: proposal.ProposalId,
            Status: "Rejected",
            Message: "پیشنهاد لغو شد و هیچ تغییری در دیتابیس اعمال نشد.",
            TargetRoute: proposal.TargetRoute));
    }

    public IReadOnlyList<AiAgentAuditEntryDto> GetAuditLogs(int limit = 100) =>
        _auditStore.ListRecent(limit);

    // ════════════════════════════════════════════════════════════════════════
    //  Tool Execution (Read-Only Immediate / Write Strictly Staged)
    // ════════════════════════════════════════════════════════════════════════

    private async Task<(string ResultJson, AiAgentToolTraceDto Trace, AiAgentPendingProposalDto? Staged)>
        ExecuteOrStageToolCallAsync(
            AiAgentRuntimeSettings settings,
            AiLlmToolCall call,
            bool proxyUsed,
            CancellationToken cancellationToken)
    {
        if (!ToolsByName.TryGetValue(call.Name, out var tool))
        {
            var msg = $"ابزار ناشناخته «{call.Name}» مسدود شد.";
            RecordAudit("tool_blocked", call.Name, "unknown", "Blocked", msg, proxyUsed);
            return (
                JsonSerializer.Serialize(new { error = msg }, JsonOptions),
                new AiAgentToolTraceDto(call.Name, "unknown", "blocked", false, msg),
                null);
        }

        var (allowed, denialReason) = _policyEvaluator.EvaluateToolAccess(
            settings,
            _currentUser,
            tool.ScopeId,
            tool.RequiredPermission);

        if (!allowed)
        {
            var reason = denialReason ?? "دسترسی مجاز نیست.";
            RecordAudit("tool_blocked", tool.Name, tool.ScopeId, "Blocked", reason, proxyUsed);
            return (
                JsonSerializer.Serialize(new { error = reason }, JsonOptions),
                new AiAgentToolTraceDto(tool.Name, tool.ScopeId, tool.IsWrite ? "write" : "read", false, reason),
                null);
        }

        try
        {
            using var argsDoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);
            var args = argsDoc.RootElement;

            if (!tool.IsWrite)
            {
                var (payload, summary) = await ExecuteReadToolAsync(tool.Name, args, cancellationToken);
                RecordAudit("tool_read", tool.Name, tool.ScopeId, "Read", summary, proxyUsed);
                return (
                    JsonSerializer.Serialize(payload, JsonOptions),
                    new AiAgentToolTraceDto(tool.Name, tool.ScopeId, "read", true, summary),
                    null);
            }
            else
            {
                var proposal = await StageWriteProposalAsync(tool, args, cancellationToken);
                var dto = proposal.ToDto(_dateTime.UtcNow);
                RecordAudit("proposal_created", tool.Name, tool.ScopeId, "Proposed", $"{proposal.Title}: {proposal.Summary}", proxyUsed);

                var toolResponse = new
                {
                    status = "pending_approval",
                    proposalId = proposal.ProposalId,
                    title = proposal.Title,
                    summary = proposal.Summary,
                    note = "هیچ تغییری هنوز در دیتابیس ثبت نشده است. کارت تأیید برای کاربر نمایش داده شد تا در صورت تمایل تأیید کند.",
                };

                return (
                    JsonSerializer.Serialize(toolResponse, JsonOptions),
                    new AiAgentToolTraceDto(tool.Name, tool.ScopeId, "write_proposal", true, $"پیشنهاد آماده شد: {proposal.Title}"),
                    dto);
            }
        }
        catch (Exception ex)
        {
            var errMsg = ex is DomainException or InvalidOperationException or KeyNotFoundException or JsonException
                ? ex.Message
                : $"خطا در ابزار {tool.Name}: {ex.Message}";
            _logger.LogWarning(ex, "AI Agent tool {Tool} failed.", tool.Name);
            RecordAudit("tool_error", tool.Name, tool.ScopeId, "Failed", errMsg, proxyUsed);

            return (
                JsonSerializer.Serialize(new { error = errMsg }, JsonOptions),
                new AiAgentToolTraceDto(tool.Name, tool.ScopeId, tool.IsWrite ? "write_proposal" : "read", false, errMsg),
                null);
        }
    }

    private async Task<(object Payload, string Summary)> ExecuteReadToolAsync(
        string toolName,
        JsonElement args,
        CancellationToken cancellationToken)
    {
        switch (toolName)
        {
            case "list_categories":
            {
                var categories = await _mediator.Send(new GetAdminCategoryOptionsQuery(), cancellationToken);
                return (
                    new { count = categories.Count, categories },
                    $"لیست {categories.Count} دسته‌بندی منو خوانده شد.");
            }

            case "search_menu_items":
            {
                var search = ReadOptionalString(args, "search");
                var categoryId = ReadOptionalGuid(args, "categoryId");
                var isActive = ReadOptionalBool(args, "isActive");
                var pageSize = Math.Clamp(ReadOptionalInt(args, "limit") ?? 15, 1, 30);

                var page = await _mediator.Send(
                    new GetAdminMenuItemsQuery(
                        Page: 1,
                        PageSize: pageSize,
                        Search: search,
                        CategoryId: categoryId,
                        IsActive: isActive),
                    cancellationToken);

                var items = page.Items.Select(m => new
                {
                    m.Id,
                    m.PersianName,
                    m.EnglishName,
                    m.CategoryId,
                    m.CategoryName,
                    m.Price,
                    m.SpecialOfferPrice,
                    m.SmallPrice,
                    m.MediumPrice,
                    m.LargePrice,
                    m.IsActive,
                    m.IsOrderable,
                    m.ShowInPublicMenu,
                    m.Featured,
                }).ToList();

                return (
                    new { totalCount = page.TotalCount, returned = items.Count, items },
                    $"تعداد {items.Count} محصول از مجموع {page.TotalCount} مورد بررسی شد.");
            }

            case "get_sales_dashboard":
            {
                var dash = await _mediator.Send(new GetAdminDashboardQuery(), cancellationToken);
                var compact = new
                {
                    dash.Sales,
                    dash.Finance,
                    dash.Orders,
                    dash.Customers,
                    topSoldItems = dash.TopSoldItems.Take(5),
                    lowStockCount = dash.LowStockItems.Count,
                    lowStockPreview = dash.LowStockItems.Take(5),
                    alerts = dash.Alerts.Take(6),
                };
                return (compact, "آمار فروش، مالی و هشدارهای داشبورد خوانده شد.");
            }

            case "get_low_stock_inventory":
            {
                var onlyLowStock = ReadOptionalBool(args, "onlyLowStock") ?? true;
                var inv = await _mediator.Send(new GetInventoryStatusQuery(), cancellationToken);
                var items = inv.Groups
                    .SelectMany(g => g.Items.Select(i => new
                    {
                        i.IngredientId,
                        i.PersianName,
                        i.Unit,
                        location = g.LocationLabel,
                        i.CurrentQuantity,
                        i.MinAlertQuantity,
                        i.IsLowStock,
                    }))
                    .Where(i => !onlyLowStock || i.IsLowStock)
                    .Take(30)
                    .ToList();

                return (
                    new { inv.TotalIngredients, inv.LowStockCount, returned = items.Count, items },
                    $"وضعیت انبار بررسی شد ({inv.LowStockCount} قلم کم‌موجود).");
            }

            case "search_customers":
            {
                var search = ReadOptionalString(args, "search");
                var hasDebt = ReadOptionalBool(args, "hasDebt");
                var limit = Math.Clamp(ReadOptionalInt(args, "limit") ?? 15, 1, 25);

                var page = await _mediator.Send(
                    new GetAdminCustomersQuery(Page: 1, PageSize: limit, Search: search, HasDebt: hasDebt),
                    cancellationToken);

                var canViewPhone = _currentUser.IsSuperAdmin || _currentUser.HasPermission(AdminPermissions.Customers.ViewPhone);
                var items = page.Items.Select(c => new
                {
                    c.Id,
                    c.PersianName,
                    phoneNumber = canViewPhone ? c.PhoneNumber : PhoneMaskingHelper.MaskMiddle(c.PhoneNumber),
                    c.TotalOrders,
                    c.TotalPaidAmount,
                    c.TotalDebtAmount,
                    c.UnpaidOrdersCount,
                    c.LoyaltyPoints,
                }).ToList();

                return (
                    new { totalCount = page.TotalCount, returned = items.Count, phonesMasked = !canViewPhone, items },
                    $"تعداد {items.Count} مشتری بررسی شد{(canViewPhone ? string.Empty : " (شماره‌ها ماسک شده)")}.");
            }

            case "list_discounts":
            {
                var search = ReadOptionalString(args, "search");
                var page = await _mediator.Send(new GetAdminDiscountsQuery(Page: 1, PageSize: 20, Search: search), cancellationToken);
                var items = page.Items.Select(d => new
                {
                    d.Id,
                    d.Name,
                    d.Code,
                    type = d.Type.ToString(),
                    valueKind = d.ValueKind.ToString(),
                    d.Value,
                    d.MaxDiscountAmount,
                    d.MinCartAmount,
                    d.IsActive,
                    d.StartsAt,
                    d.EndsAt,
                }).ToList();

                return (
                    new { totalCount = page.TotalCount, items },
                    $"لیست {items.Count} تخفیف خوانده شد.");
            }

            default:
                throw new DomainException($"ابزار خواندنی «{toolName}» پیاده‌سازی نشده است.");
        }
    }

    private async Task<AiAgentPendingProposalRecord> StageWriteProposalAsync(
        AiLlmToolSchema tool,
        JsonElement args,
        CancellationToken cancellationToken)
    {
        var userId = RequireCurrentUserId();
        var userName = ResolveActorName();
        var now = _dateTime.UtcNow;

        switch (tool.Name)
        {
            case "propose_create_category":
            {
                var name = RequireString(args, "name", "نام فارسی دسته‌بندی الزامی است.");
                var slug = (ReadOptionalString(args, "slug") ?? GenerateSlug(name)).Trim().ToLowerInvariant();
                var displayOrder = Math.Max(0, ReadOptionalInt(args, "displayOrder") ?? 0);
                var isActive = ReadOptionalBool(args, "isActive") ?? true;

                var normalizedArgs = new CreateCategoryProposalArgs(name, slug, displayOrder, isActive);
                var preview = new List<AiAgentPreviewFieldDto>
                {
                    new("نام دسته‌بندی", name),
                    new("شناسه انگلیسی (Slug)", slug),
                    new("ترتیب نمایش", displayOrder.ToString(CultureInfo.InvariantCulture)),
                    new("وضعیت", isActive ? "فعال" : "غیرفعال"),
                };

                return _actionStore.Add(new AiAgentPendingProposalRecord
                {
                    OwnerUserId = userId,
                    OwnerName = userName,
                    ToolName = tool.Name,
                    ScopeId = tool.ScopeId,
                    RequiredPermission = tool.RequiredPermission,
                    Title = $"ایجاد دسته‌بندی «{name}»",
                    Summary = $"دسته‌بندی جدید با نام «{name}» و اسلاگ «{slug}» ساخته شود.",
                    TargetRoute = "/category",
                    PreviewFields = preview,
                    ArgumentsJson = JsonSerializer.Serialize(normalizedArgs, JsonOptions),
                    CreatedAtUtc = now,
                    ExpiresAtUtc = now.AddMinutes(15),
                });
            }

            case "propose_create_menu_item":
            {
                var persianName = RequireString(args, "persianName", "نام فارسی محصول الزامی است.");
                var category = await ResolveCategoryAsync(
                    ReadOptionalGuid(args, "categoryId"),
                    ReadOptionalString(args, "categoryName"),
                    cancellationToken);

                var englishName = (ReadOptionalString(args, "englishName") ?? string.Empty).Trim();
                var description = (ReadOptionalString(args, "description") ?? string.Empty).Trim();
                var price = ReadOptionalDecimal(args, "price");
                var specialOfferPrice = ReadOptionalDecimal(args, "specialOfferPrice");
                var smallPrice = ReadOptionalDecimal(args, "smallPrice");
                var mediumPrice = ReadOptionalDecimal(args, "mediumPrice");
                var largePrice = ReadOptionalDecimal(args, "largePrice");
                var preparingMinutes = ReadOptionalInt(args, "preparingDurationMinutes");
                var calories = ReadOptionalInt(args, "calories");
                var volume = ReadOptionalString(args, "volume");
                var badge = ReadOptionalString(args, "badge");
                var featured = ReadOptionalBool(args, "featured") ?? false;
                var isActive = ReadOptionalBool(args, "isActive") ?? true;
                var showInPublicMenu = ReadOptionalBool(args, "showInPublicMenu") ?? true;
                var tags = ReadOptionalStringList(args, "tags");

                ValidateNonNegative(price, "قیمت پایه");
                ValidateNonNegative(specialOfferPrice, "قیمت ویژه");
                ValidateNonNegative(smallPrice, "قیمت سایز کوچک");
                ValidateNonNegative(mediumPrice, "قیمت سایز متوسط");
                ValidateNonNegative(largePrice, "قیمت سایز بزرگ");

                var hasPrice = price is > 0 || specialOfferPrice is > 0 || smallPrice.HasValue || mediumPrice.HasValue || largePrice.HasValue;
                var isOrderable = ReadOptionalBool(args, "isOrderable") ?? hasPrice;
                if (isOrderable && !hasPrice)
                {
                    isOrderable = false;
                }

                var shortLabel = persianName.Length >= 2 ? persianName[..2] : persianName;
                var normalizedArgs = new CreateMenuItemProposalArgs(
                    category.Id,
                    persianName,
                    englishName,
                    description,
                    price,
                    specialOfferPrice,
                    smallPrice,
                    mediumPrice,
                    largePrice,
                    preparingMinutes,
                    calories,
                    volume,
                    badge,
                    featured,
                    isActive,
                    isOrderable,
                    showInPublicMenu,
                    shortLabel,
                    tags);

                var preview = new List<AiAgentPreviewFieldDto>
                {
                    new("نام فارسی", persianName),
                    new("دسته‌بندی", category.Name),
                };
                if (!string.IsNullOrWhiteSpace(englishName)) preview.Add(new("نام انگلیسی", englishName));
                if (price.HasValue) preview.Add(new("قیمت پایه", FormatToman(price.Value)));
                if (specialOfferPrice.HasValue) preview.Add(new("قیمت ویژه", FormatToman(specialOfferPrice.Value)));
                if (smallPrice.HasValue) preview.Add(new("قیمت کوچک", FormatToman(smallPrice.Value)));
                if (mediumPrice.HasValue) preview.Add(new("قیمت متوسط", FormatToman(mediumPrice.Value)));
                if (largePrice.HasValue) preview.Add(new("قیمت بزرگ", FormatToman(largePrice.Value)));
                if (!string.IsNullOrWhiteSpace(description)) preview.Add(new("توضیحات", description));
                if (!string.IsNullOrWhiteSpace(badge)) preview.Add(new("بج / نشان", badge));
                preview.Add(new("وضعیت نمایش", $"{(isActive ? "فعال" : "غیرفعال")} • {(showInPublicMenu ? "نمایش در منوی عمومی" : "فقط صندوق POS")}"));

                return _actionStore.Add(new AiAgentPendingProposalRecord
                {
                    OwnerUserId = userId,
                    OwnerName = userName,
                    ToolName = tool.Name,
                    ScopeId = tool.ScopeId,
                    RequiredPermission = tool.RequiredPermission,
                    Title = $"تعریف محصول جدید «{persianName}»",
                    Summary = $"محصول «{persianName}» در دسته «{category.Name}»{(price.HasValue ? $" با قیمت {FormatToman(price.Value)}" : string.Empty)} ثبت شود.",
                    TargetRoute = "/menu-items",
                    PreviewFields = preview,
                    ArgumentsJson = JsonSerializer.Serialize(normalizedArgs, JsonOptions),
                    CreatedAtUtc = now,
                    ExpiresAtUtc = now.AddMinutes(15),
                });
            }

            case "propose_update_menu_item":
            {
                var menuItemId = ReadOptionalGuid(args, "menuItemId");
                var lookupName = ReadOptionalString(args, "currentPersianName");
                var existing = await ResolveExistingMenuItemAsync(menuItemId, lookupName, cancellationToken);

                var newPersianName = ReadOptionalString(args, "persianName");
                var newEnglishName = ReadOptionalString(args, "englishName");
                var newDescription = ReadOptionalString(args, "description");
                var newPrice = ReadOptionalDecimal(args, "price");
                var newSpecialOfferPrice = ReadOptionalDecimal(args, "specialOfferPrice");
                var newIsActive = ReadOptionalBool(args, "isActive");
                var newIsOrderable = ReadOptionalBool(args, "isOrderable");
                var newShowInPublicMenu = ReadOptionalBool(args, "showInPublicMenu");
                var newFeatured = ReadOptionalBool(args, "featured");
                var newBadge = ReadOptionalString(args, "badge");

                ValidateNonNegative(newPrice, "قیمت جدید");
                ValidateNonNegative(newSpecialOfferPrice, "قیمت ویژه جدید");

                var preview = new List<AiAgentPreviewFieldDto>
                {
                    new("محصول انتخاب‌شده", existing.PersianName),
                };
                if (!string.IsNullOrWhiteSpace(newPersianName) && newPersianName != existing.PersianName)
                    preview.Add(new("نام جدید", $"{existing.PersianName} ← {newPersianName}"));
                if (!string.IsNullOrWhiteSpace(newEnglishName))
                    preview.Add(new("نام انگلیسی جدید", newEnglishName));
                if (newPrice.HasValue)
                    preview.Add(new("تغییر قیمت", $"{FormatToman(existing.Price)} ← {FormatToman(newPrice.Value)}"));
                if (newSpecialOfferPrice.HasValue)
                    preview.Add(new("قیمت ویژه جدید", FormatToman(newSpecialOfferPrice.Value)));
                if (newDescription is not null)
                    preview.Add(new("توضیحات جدید", newDescription));
                if (newIsActive.HasValue)
                    preview.Add(new("وضعیت فعال", newIsActive.Value ? "فعال" : "غیرفعال"));
                if (newIsOrderable.HasValue)
                    preview.Add(new("امکان سفارش", newIsOrderable.Value ? "قابل سفارش" : "ناموجود / غیرقابل سفارش"));
                if (newShowInPublicMenu.HasValue)
                    preview.Add(new("نمایش در منوی عمومی", newShowInPublicMenu.Value ? "بله" : "خیر"));
                if (newFeatured.HasValue)
                    preview.Add(new("پیشنهاد ویژه", newFeatured.Value ? "بله" : "خیر"));
                if (newBadge is not null)
                    preview.Add(new("بج", newBadge));

                if (preview.Count <= 1)
                {
                    throw new DomainException("هیچ فیلدی برای ویرایش محصول مشخص نشده است.");
                }

                var normalizedArgs = new UpdateMenuItemProposalArgs(
                    existing.Id,
                    newPersianName,
                    newEnglishName,
                    newDescription,
                    newPrice,
                    newSpecialOfferPrice,
                    newIsActive,
                    newIsOrderable,
                    newShowInPublicMenu,
                    newFeatured,
                    newBadge);

                return _actionStore.Add(new AiAgentPendingProposalRecord
                {
                    OwnerUserId = userId,
                    OwnerName = userName,
                    ToolName = tool.Name,
                    ScopeId = tool.ScopeId,
                    RequiredPermission = tool.RequiredPermission,
                    Title = $"ویرایش محصول «{existing.PersianName}»",
                    Summary = $"تغییرات پیشنهادی روی محصول «{existing.PersianName}» اعمال شود (سایر اطلاعات و عکس‌ها حفظ می‌شوند).",
                    TargetRoute = "/menu-items",
                    PreviewFields = preview,
                    ArgumentsJson = JsonSerializer.Serialize(normalizedArgs, JsonOptions),
                    CreatedAtUtc = now,
                    ExpiresAtUtc = now.AddMinutes(15),
                });
            }

            case "propose_create_discount":
            {
                var name = RequireString(args, "name", "عنوان تخفیف الزامی است.");
                var code = (ReadOptionalString(args, "code") ?? string.Empty).Trim().ToUpperInvariant();
                var valueKindRaw = (ReadOptionalString(args, "valueKind") ?? "Percentage").Trim();
                var valueKind = string.Equals(valueKindRaw, "FixedAmount", StringComparison.OrdinalIgnoreCase)
                    ? DiscountValueKind.FixedAmount
                    : DiscountValueKind.Percentage;
                var value = ReadOptionalDecimal(args, "value") ?? throw new DomainException("مقدار تخفیف الزامی است.");
                if (value <= 0)
                {
                    throw new DomainException("مقدار تخفیف باید بیشتر از صفر باشد.");
                }
                if (valueKind == DiscountValueKind.Percentage && value > 100)
                {
                    throw new DomainException("درصد تخفیف نمی‌تواند بیشتر از ۱۰۰ باشد.");
                }

                var maxDiscountAmount = ReadOptionalDecimal(args, "maxDiscountAmount");
                var minCartAmount = Math.Max(0, ReadOptionalDecimal(args, "minCartAmount") ?? 0);
                var maxTotalUses = ReadOptionalInt(args, "maxTotalUses");
                var maxUsesPerCustomer = ReadOptionalInt(args, "maxUsesPerCustomer");
                var validDays = ReadOptionalInt(args, "validDays");
                var description = ReadOptionalString(args, "description");
                var isActive = ReadOptionalBool(args, "isActive") ?? true;

                DateTimeOffset? startsAt = validDays is > 0 ? now : null;
                DateTimeOffset? endsAt = validDays is > 0 ? now.AddDays(Math.Clamp(validDays.Value, 1, 365)) : null;

                var normalizedArgs = new CreateDiscountProposalArgs(
                    name,
                    description,
                    string.IsNullOrWhiteSpace(code) ? null : code,
                    valueKind,
                    value,
                    maxDiscountAmount,
                    minCartAmount,
                    startsAt,
                    endsAt,
                    isActive,
                    maxTotalUses,
                    maxUsesPerCustomer);

                var preview = new List<AiAgentPreviewFieldDto>
                {
                    new("عنوان تخفیف", name),
                    new("کد تخفیف", string.IsNullOrWhiteSpace(code) ? "بدون کد (خودکار)" : code),
                    new("مقدار تخفیف", valueKind == DiscountValueKind.Percentage ? $"{value:0.##}٪" : FormatToman(value)),
                    new("حداقل سبد خرید", minCartAmount > 0 ? FormatToman(minCartAmount) : "بدون حداقل"),
                };
                if (maxDiscountAmount.HasValue) preview.Add(new("سقف تخفیف", FormatToman(maxDiscountAmount.Value)));
                if (maxTotalUses.HasValue) preview.Add(new("سقف کل استفاده", $"{maxTotalUses.Value} بار"));
                if (validDays is > 0) preview.Add(new("مدت اعتبار", $"{validDays.Value} روز از الان"));
                preview.Add(new("وضعیت", isActive ? "فعال" : "غیرفعال"));

                return _actionStore.Add(new AiAgentPendingProposalRecord
                {
                    OwnerUserId = userId,
                    OwnerName = userName,
                    ToolName = tool.Name,
                    ScopeId = tool.ScopeId,
                    RequiredPermission = tool.RequiredPermission,
                    Title = $"ایجاد تخفیف «{name}»",
                    Summary = $"تخفیف {(valueKind == DiscountValueKind.Percentage ? $"{value:0.##}٪" : FormatToman(value))}{(string.IsNullOrWhiteSpace(code) ? string.Empty : $" با کد {code}")} ثبت شود.",
                    TargetRoute = "/discounts",
                    PreviewFields = preview,
                    ArgumentsJson = JsonSerializer.Serialize(normalizedArgs, JsonOptions),
                    CreatedAtUtc = now,
                    ExpiresAtUtc = now.AddMinutes(15),
                });
            }

            default:
                throw new DomainException($"ابزار نوشتنی «{tool.Name}» پشتیبانی نمی‌شود.");
        }
    }

    private async Task<(Guid EntityId, string Message)> ExecuteApprovedProposalAsync(
        AiAgentPendingProposalRecord proposal,
        CancellationToken cancellationToken)
    {
        switch (proposal.ToolName)
        {
            case "propose_create_category":
            {
                var p = JsonSerializer.Deserialize<CreateCategoryProposalArgs>(proposal.ArgumentsJson, JsonOptions)
                    ?? throw new DomainException("اطلاعات پیشنهاد نامعتبر است.");

                var id = await _mediator.Send(
                    new UpsertCategoryCommand(
                        Id: null,
                        Slug: p.Slug,
                        Name: p.Name,
                        DisplayOrder: p.DisplayOrder,
                        IsActive: p.IsActive,
                        ImageUrl: null),
                    cancellationToken);

                return (id, $"دسته‌بندی «{p.Name}» با موفقیت ثبت شد.");
            }

            case "propose_create_menu_item":
            {
                var p = JsonSerializer.Deserialize<CreateMenuItemProposalArgs>(proposal.ArgumentsJson, JsonOptions)
                    ?? throw new DomainException("اطلاعات پیشنهاد نامعتبر است.");

                var id = await _mediator.Send(
                    new UpsertMenuItemCommand(
                        Id: null,
                        CategoryId: p.CategoryId,
                        PersianName: p.PersianName,
                        EnglishName: p.EnglishName,
                        Description: p.Description,
                        ImageUrl: null,
                        GalleryImageUrls: Array.Empty<string>(),
                        SpecialOfferPrice: p.SpecialOfferPrice,
                        TaxPercent: 0m,
                        IsOrderable: p.IsOrderable,
                        PreparingDurationMinutes: p.PreparingDurationMinutes,
                        Calories: p.Calories,
                        Allergens: Array.Empty<string>(),
                        Volume: p.Volume,
                        SmallPrice: p.SmallPrice,
                        SmallSpecialOfferPrice: null,
                        SmallVolume: null,
                        SmallName: null,
                        MediumPrice: p.MediumPrice,
                        MediumSpecialOfferPrice: null,
                        MediumVolume: null,
                        MediumName: null,
                        LargePrice: p.LargePrice,
                        LargeSpecialOfferPrice: null,
                        LargeVolume: null,
                        LargeName: null,
                        Tags: p.Tags ?? Array.Empty<string>(),
                        Badge: p.Badge,
                        Featured: p.Featured,
                        Accent: DefaultAccent,
                        ShortLabel: p.ShortLabel,
                        DisplayOrder: 0,
                        IsActive: p.IsActive,
                        Price: p.Price,
                        PurchasePrice: null,
                        TrackInventory: false,
                        StockQuantity: null,
                        MinStockAlert: null,
                        PriceChangeNote: "ایجادشده با تأیید مدیر از طریق ایجنت هوشمند",
                        ShowInPublicMenu: p.ShowInPublicMenu),
                    cancellationToken);

                return (id, $"محصول «{p.PersianName}» با موفقیت در منو ثبت شد.");
            }

            case "propose_update_menu_item":
            {
                var p = JsonSerializer.Deserialize<UpdateMenuItemProposalArgs>(proposal.ArgumentsJson, JsonOptions)
                    ?? throw new DomainException("اطلاعات پیشنهاد نامعتبر است.");

                var existing = await _dbContext.MenuItems
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.Id == p.MenuItemId, cancellationToken)
                    ?? throw new KeyNotFoundException("محصول مورد نظر در دیتابیس یافت نشد.");

                var existingStock = await _dbContext.MenuItemStocks
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.MenuItemId == existing.Id, cancellationToken);

                var id = await _mediator.Send(
                    new UpsertMenuItemCommand(
                        Id: existing.Id,
                        CategoryId: existing.CategoryId,
                        PersianName: !string.IsNullOrWhiteSpace(p.PersianName) ? p.PersianName.Trim() : existing.PersianName,
                        EnglishName: p.EnglishName is not null ? p.EnglishName.Trim() : existing.EnglishName,
                        Description: p.Description is not null ? p.Description.Trim() : existing.Description,
                        ImageUrl: existing.ImageUrl,
                        GalleryImageUrls: existing.GalleryImageUrls,
                        SpecialOfferPrice: p.SpecialOfferPrice ?? existing.SpecialOfferPrice,
                        TaxPercent: existing.TaxPercent,
                        IsOrderable: p.IsOrderable ?? existing.IsOrderable,
                        PreparingDurationMinutes: existing.PreparingDurationMinutes,
                        Calories: existing.Calories,
                        Allergens: existing.Allergens,
                        Volume: existing.Volume,
                        SmallPrice: existing.SmallPrice,
                        SmallSpecialOfferPrice: existing.SmallSpecialOfferPrice,
                        SmallVolume: existing.SmallVolume,
                        SmallName: existing.SmallName,
                        MediumPrice: existing.MediumPrice,
                        MediumSpecialOfferPrice: existing.MediumSpecialOfferPrice,
                        MediumVolume: existing.MediumVolume,
                        MediumName: existing.MediumName,
                        LargePrice: existing.LargePrice,
                        LargeSpecialOfferPrice: existing.LargeSpecialOfferPrice,
                        LargeVolume: existing.LargeVolume,
                        LargeName: existing.LargeName,
                        Tags: existing.Tags,
                        Badge: p.Badge is not null ? (string.IsNullOrWhiteSpace(p.Badge) ? null : p.Badge.Trim()) : existing.Badge,
                        Featured: p.Featured ?? existing.Featured,
                        Accent: string.IsNullOrWhiteSpace(existing.Accent) ? DefaultAccent : existing.Accent,
                        ShortLabel: existing.ShortLabel,
                        DisplayOrder: existing.DisplayOrder,
                        IsActive: p.IsActive ?? existing.IsActive,
                        Price: p.Price ?? existing.Price,
                        PurchasePrice: existing.PurchasePrice,
                        TrackInventory: existingStock is not null,
                        StockQuantity: existingStock?.CurrentQuantity,
                        MinStockAlert: existingStock?.MinAlertQuantity,
                        PriceChangeNote: "ویرایش‌شده با تأیید مدیر از طریق ایجنت هوشمند",
                        ShowInPublicMenu: p.ShowInPublicMenu ?? existing.ShowInPublicMenu),
                    cancellationToken);

                return (id, $"محصول «{existing.PersianName}» با موفقیت بروزرسانی شد.");
            }

            case "propose_create_discount":
            {
                var p = JsonSerializer.Deserialize<CreateDiscountProposalArgs>(proposal.ArgumentsJson, JsonOptions)
                    ?? throw new DomainException("اطلاعات پیشنهاد نامعتبر است.");

                var id = await _mediator.Send(
                    new UpsertDiscountCommand(
                        Id: null,
                        Name: p.Name,
                        Description: p.Description,
                        Code: p.Code,
                        Type: DiscountType.AmountOff,
                        ValueKind: p.ValueKind,
                        Value: p.Value,
                        MaxDiscountAmount: p.MaxDiscountAmount,
                        MinCartAmount: p.MinCartAmount,
                        StartsAt: p.StartsAt,
                        EndsAt: p.EndsAt,
                        IsActive: p.IsActive,
                        Priority: 10,
                        IsStackable: false,
                        MaxTotalUses: p.MaxTotalUses,
                        MaxUsesPerCustomer: p.MaxUsesPerCustomer,
                        AppliesTo: DiscountAppliesTo.Order,
                        CustomerGroup: DiscountCustomerGroup.All,
                        MenuItemIds: Array.Empty<Guid>(),
                        CategoryIds: Array.Empty<Guid>(),
                        Schedules: Array.Empty<DiscountScheduleInput>()),
                    cancellationToken);

                return (id, $"تخفیف «{p.Name}» با موفقیت ثبت شد.");
            }

            default:
                throw new DomainException($"عملیات «{proposal.ToolName}» پشتیبانی نمی‌شود.");
        }
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Helpers & Tool Definitions
    // ════════════════════════════════════════════════════════════════════════

    private async Task<AdminCategoryOptionDto> ResolveCategoryAsync(
        Guid? categoryId,
        string? categoryName,
        CancellationToken cancellationToken)
    {
        var categories = await _mediator.Send(new GetAdminCategoryOptionsQuery(), cancellationToken);
        if (categoryId.HasValue)
        {
            var match = categories.FirstOrDefault(c => c.Id == categoryId.Value);
            if (match is not null)
            {
                return match;
            }
        }

        if (!string.IsNullOrWhiteSpace(categoryName))
        {
            var needle = categoryName.Trim();
            var exact = categories.FirstOrDefault(c => string.Equals(c.Name.Trim(), needle, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                return exact;
            }

            var partial = categories.FirstOrDefault(c =>
                c.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || needle.Contains(c.Name, StringComparison.OrdinalIgnoreCase));
            if (partial is not null)
            {
                return partial;
            }
        }

        throw new DomainException("دسته‌بندی مورد نظر پیدا نشد. ابتدا از ابزار list_categories نام یا شناسه دقیق دسته‌بندی را بخوانید.");
    }

    private async Task<MenuItem> ResolveExistingMenuItemAsync(
        Guid? menuItemId,
        string? persianName,
        CancellationToken cancellationToken)
    {
        if (menuItemId.HasValue)
        {
            var byId = await _dbContext.MenuItems
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == menuItemId.Value, cancellationToken);
            if (byId is not null)
            {
                return byId;
            }
        }

        if (!string.IsNullOrWhiteSpace(persianName))
        {
            var needle = persianName.Trim().ToLowerInvariant();
            var byName = await _dbContext.MenuItems
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.PersianName.ToLower() == needle, cancellationToken);
            if (byName is not null)
            {
                return byName;
            }
        }

        throw new DomainException("محصول مورد نظر برای ویرایش یافت نشد. لطفاً ابتدا با search_menu_items شناسه دقیق محصول را پیدا کنید.");
    }

    private AiAgentSettingsDto ToSettingsDto(AiAgentRuntimeSettings settings)
    {
        var scopes = _policyEvaluator.EvaluateAllScopes(settings, _currentUser);
        return new AiAgentSettingsDto(
            Enabled: settings.Enabled,
            Provider: settings.Provider,
            Model: settings.Model,
            HasApiKey: !string.IsNullOrWhiteSpace(settings.ApiKey),
            MaskedApiKey: MaskSecret(settings.ApiKey),
            CustomBaseUrl: settings.CustomBaseUrl,
            EffectiveBaseUrl: _policyEvaluator.ResolveEffectiveBaseUrl(settings),
            ProxyEnabled: settings.ProxyEnabled,
            ProxyUrl: settings.ProxyUrl,
            ProxyUsername: settings.ProxyUsername,
            HasProxyPassword: !string.IsNullOrWhiteSpace(settings.ProxyPassword),
            MaxToolSteps: settings.MaxToolSteps,
            RequestTimeoutSeconds: settings.RequestTimeoutSeconds,
            RequireWriteApproval: true,
            Scopes: scopes,
            UpdatedAtUtc: settings.UpdatedAtUtc,
            UpdatedBy: settings.UpdatedBy);
    }

    private void RecordAudit(
        string actionType,
        string toolName,
        string scopeId,
        string outcome,
        string summary,
        bool proxyUsed)
    {
        _auditStore.Record(new AiAgentAuditEntryDto(
            Id: Guid.NewGuid(),
            TimestampUtc: _dateTime.UtcNow,
            ActorUserId: _currentUser.UserId ?? "unknown",
            ActorName: ResolveActorName(),
            ActionType: actionType,
            ToolName: toolName,
            ScopeId: scopeId,
            Outcome: outcome,
            Summary: summary,
            ProxyUsed: proxyUsed));
    }

    private string RequireCurrentUserId()
    {
        if (!_currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(_currentUser.UserId))
        {
            throw new DomainException("احراز هویت کاربر انجام نشده است.");
        }

        return _currentUser.UserId;
    }

    private string ResolveActorName() =>
        string.IsNullOrWhiteSpace(_currentUser.UserId) ? "admin" : _currentUser.UserId;

    private static string BuildSystemPrompt(
        IReadOnlyList<AiAgentScopeStatusDto> scopes,
        IReadOnlyList<AiLlmToolSchema> allowedTools)
    {
        var activeScopeLines = scopes
            .Where(s => s.EffectiveAllowed)
            .Select(s => $"- {s.SectionTitle}: {s.Label} ({s.Id})")
            .ToList();

        var disabledScopeLines = scopes
            .Where(s => !s.EffectiveAllowed)
            .Select(s => $"- {s.SectionTitle}: {s.Label}")
            .ToList();

        return $"""
            تو «دستیار هوشمند مدیریت کافه شوگریستا» هستی. همیشه به زبان فارسی روان، دقیق، مودبانه و کوتاه پاسخ بده.
            واحد پول در کل سیستم «تومان» است.

            قوانین امنیتی سخت‌گیرانه:
            1. هرگز نمی‌توانی مستقیماً داده‌ای در دیتابیس تغییر دهی یا حذف کنی. ابزارهای نوشتنی (propose_*) فقط یک «کارت پیش‌نمایش و تأیید» برای مدیر می‌سازند و ثبت نهایی تنها پس از کلیک تأیید مدیر انجام می‌شود.
            2. پیش از پیشنهاد ساخت محصول جدید، حتماً با ابزار list_categories دسته‌بندی‌های واقعی سیستم را بررسی کن و شناسه دقیق دسته‌بندی را استفاده کن.
            3. پیش از پیشنهاد ویرایش محصول، حتماً با ابزار search_menu_items محصول دقیق را پیدا کن و menuItemId را استفاده کن.
            4. اگر کاربری کاری خواست که دسترسی آن غیرفعال است، محترمانه توضیح بده که این دسترسی در بخش «دسترسی‌های داینامیک ایجنت» غیرفعال است و می‌توان آن را فعال کرد.
            5. هرگز اطلاعات جعلی یا اعداد ساختگی ارائه نده؛ برای گزارش‌ها همیشه از ابزارهای خواندنی استفاده کن.

            حوزه‌های مجاز فعلی برای این کاربر ({allowedTools.Count} ابزار فعال):
            {(activeScopeLines.Count > 0 ? string.Join("\n", activeScopeLines) : "- هیچ ابزاری فعال نیست (فقط گفتگوی عمومی)")}

            حوزه‌های غیرفعال / بدون دسترسی:
            {(disabledScopeLines.Count > 0 ? string.Join("\n", disabledScopeLines) : "- همه حوزه‌ها فعال هستند")}
            """;
    }

    private static IReadOnlyList<AiLlmToolSchema> BuildToolCatalog()
    {
        static JsonElement Schema(string json)
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }

        return
        [
            new(
                Name: "list_categories",
                Description: "دریافت لیست تمام دسته‌بندی‌های منو به همراه شناسه (id) و نام آن‌ها.",
                ScopeId: AiAgentScopeCatalog.CategoriesRead,
                IsWrite: false,
                RequiredPermission: AdminPermissions.Categories.View,
                ParametersSchema: Schema("""{"type":"object","properties":{}}""")),
            new(
                Name: "search_menu_items",
                Description: "جستجو و مشاهده لیست محصولات منو (نام، قیمت، دسته‌بندی، وضعیت فعال).",
                ScopeId: AiAgentScopeCatalog.MenuItemsRead,
                IsWrite: false,
                RequiredPermission: AdminPermissions.MenuItems.View,
                ParametersSchema: Schema("""
                {
                  "type": "object",
                  "properties": {
                    "search": { "type": "string", "description": "عبارت جستجو در نام فارسی یا انگلیسی محصول" },
                    "categoryId": { "type": "string", "description": "شناسه GUID دسته‌بندی (اختیاری)" },
                    "isActive": { "type": "boolean", "description": "فیلتر فعال/غیرفعال (اختیاری)" },
                    "limit": { "type": "integer", "description": "حداکثر تعداد نتیجه (پیش‌فرض ۱۵)" }
                  }
                }
                """)),
            new(
                Name: "get_sales_dashboard",
                Description: "دریافت خلاصه فروش روزانه/هفتگی/ماهانه، موجودی نقد، بدهکاران، پرفروش‌ترین محصولات و هشدارهای مدیریتی.",
                ScopeId: AiAgentScopeCatalog.AnalyticsRead,
                IsWrite: false,
                RequiredPermission: AdminPermissions.Dashboard.View,
                ParametersSchema: Schema("""{"type":"object","properties":{}}""")),
            new(
                Name: "get_low_stock_inventory",
                Description: "بررسی وضعیت انبار مواد اولیه و لیست اقلام زیر حد هشدار کمبود موجودی.",
                ScopeId: AiAgentScopeCatalog.InventoryRead,
                IsWrite: false,
                RequiredPermission: AdminPermissions.Inventory.View,
                ParametersSchema: Schema("""
                {
                  "type": "object",
                  "properties": {
                    "onlyLowStock": { "type": "boolean", "description": "اگر true باشد فقط اقلام کم‌موجود برگردانده می‌شوند (پیش‌فرض true)" }
                  }
                }
                """)),
            new(
                Name: "search_customers",
                Description: "جستجوی مشتریان باشگاه و بررسی سفارش‌ها یا مانده بدهی آن‌ها.",
                ScopeId: AiAgentScopeCatalog.CustomersRead,
                IsWrite: false,
                RequiredPermission: AdminPermissions.Customers.View,
                ParametersSchema: Schema("""
                {
                  "type": "object",
                  "properties": {
                    "search": { "type": "string", "description": "نام یا شماره مشتری" },
                    "hasDebt": { "type": "boolean", "description": "اگر true باشد فقط مشتریان بدهکار را می‌آورد" },
                    "limit": { "type": "integer", "description": "حداکثر تعداد نتیجه (پیش‌فرض ۱۵)" }
                  }
                }
                """)),
            new(
                Name: "list_discounts",
                Description: "مشاهده لیست تخفیف‌ها و کدهای تخفیف تعریف‌شده در سیستم.",
                ScopeId: AiAgentScopeCatalog.DiscountsRead,
                IsWrite: false,
                RequiredPermission: AdminPermissions.Discounts.View,
                ParametersSchema: Schema("""
                {
                  "type": "object",
                  "properties": {
                    "search": { "type": "string", "description": "جستجو بر اساس نام یا کد تخفیف" }
                  }
                }
                """)),
            new(
                Name: "propose_create_category",
                Description: "ساخت پیشنهاد (منتظر تأیید مدیر) برای ایجاد یک دسته‌بندی جدید در منو.",
                ScopeId: AiAgentScopeCatalog.CategoriesWrite,
                IsWrite: true,
                RequiredPermission: AdminPermissions.Categories.Create,
                ParametersSchema: Schema("""
                {
                  "type": "object",
                  "properties": {
                    "name": { "type": "string", "description": "نام فارسی دسته‌بندی" },
                    "slug": { "type": "string", "description": "شناسه انگلیسی کوتاه با حروف کوچک و خط تیره (مثل iced-coffee)" },
                    "displayOrder": { "type": "integer", "description": "ترتیب نمایش (اختیاری)" },
                    "isActive": { "type": "boolean", "description": "فعال باشد؟ (پیش‌فرض true)" }
                  },
                  "required": ["name"]
                }
                """)),
            new(
                Name: "propose_create_menu_item",
                Description: "ساخت پیشنهاد (منتظر تأیید مدیر) برای تعریف یک محصول جدید در منو. ابتدا با list_categories شناسه یا نام دقیق دسته‌بندی را بررسی کن.",
                ScopeId: AiAgentScopeCatalog.MenuItemsWrite,
                IsWrite: true,
                RequiredPermission: AdminPermissions.MenuItems.Create,
                ParametersSchema: Schema("""
                {
                  "type": "object",
                  "properties": {
                    "persianName": { "type": "string", "description": "نام فارسی محصول" },
                    "englishName": { "type": "string", "description": "نام انگلیسی محصول" },
                    "categoryId": { "type": "string", "description": "شناسه GUID دسته‌بندی" },
                    "categoryName": { "type": "string", "description": "نام دسته‌بندی (در صورتی که categoryId ارسال نشد)" },
                    "description": { "type": "string", "description": "توضیح کوتاه و جذاب محصول برای مشتری" },
                    "price": { "type": "number", "description": "قیمت پایه به تومان" },
                    "specialOfferPrice": { "type": "number", "description": "قیمت تخفیف‌خورده به تومان (اختیاری)" },
                    "smallPrice": { "type": "number", "description": "قیمت سایز کوچک به تومان (اختیاری)" },
                    "mediumPrice": { "type": "number", "description": "قیمت سایز متوسط به تومان (اختیاری)" },
                    "largePrice": { "type": "number", "description": "قیمت سایز بزرگ به تومان (اختیاری)" },
                    "preparingDurationMinutes": { "type": "integer", "description": "زمان آماده‌سازی به دقیقه (اختیاری)" },
                    "calories": { "type": "integer", "description": "کالری تقریبی (اختیاری)" },
                    "volume": { "type": "string", "description": "حجم یا وزن (مثل 250ml)" },
                    "badge": { "type": "string", "description": "برچسب کوتاه روی کارت (مثل جدید یا پیشنهاد باریستا)" },
                    "featured": { "type": "boolean", "description": "پیشنهاد ویژه باشد؟" },
                    "isActive": { "type": "boolean", "description": "فعال باشد؟ (پیش‌فرض true)" },
                    "showInPublicMenu": { "type": "boolean", "description": "در منوی عمومی نمایش داده شود؟ (پیش‌فرض true)" }
                  },
                  "required": ["persianName"]
                }
                """)),
            new(
                Name: "propose_update_menu_item",
                Description: "ساخت پیشنهاد (منتظر تأیید مدیر) برای ویرایش قیمت، توضیحات یا وضعیت یک محصول موجود بدون حذف سایر مشخصات و عکس‌ها.",
                ScopeId: AiAgentScopeCatalog.MenuItemsWrite,
                IsWrite: true,
                RequiredPermission: AdminPermissions.MenuItems.Update,
                ParametersSchema: Schema("""
                {
                  "type": "object",
                  "properties": {
                    "menuItemId": { "type": "string", "description": "شناسه GUID محصول" },
                    "currentPersianName": { "type": "string", "description": "نام فعلی محصول (در صورت نبود menuItemId)" },
                    "persianName": { "type": "string", "description": "نام فارسی جدید (اختیاری)" },
                    "englishName": { "type": "string", "description": "نام انگلیسی جدید (اختیاری)" },
                    "description": { "type": "string", "description": "توضیحات جدید (اختیاری)" },
                    "price": { "type": "number", "description": "قیمت پایه جدید به تومان (اختیاری)" },
                    "specialOfferPrice": { "type": "number", "description": "قیمت ویژه جدید به تومان (اختیاری)" },
                    "isActive": { "type": "boolean", "description": "فعال/غیرفعال (اختیاری)" },
                    "isOrderable": { "type": "boolean", "description": "قابل سفارش باشد؟ (اختیاری)" },
                    "showInPublicMenu": { "type": "boolean", "description": "نمایش در منوی عمومی (اختیاری)" },
                    "featured": { "type": "boolean", "description": "پیشنهاد ویژه (اختیاری)" },
                    "badge": { "type": "string", "description": "بج جدید (اختیاری)" }
                  }
                }
                """)),
            new(
                Name: "propose_create_discount",
                Description: "ساخت پیشنهاد (منتظر تأیید مدیر) برای ایجاد یک کد تخفیف یا تخفیف سبد خرید جدید.",
                ScopeId: AiAgentScopeCatalog.DiscountsWrite,
                IsWrite: true,
                RequiredPermission: AdminPermissions.Discounts.Create,
                ParametersSchema: Schema("""
                {
                  "type": "object",
                  "properties": {
                    "name": { "type": "string", "description": "عنوان تخفیف (مثل تخفیف زمستانی)" },
                    "code": { "type": "string", "description": "کد تخفیف لاتین (مثل WINTER15)" },
                    "valueKind": { "type": "string", "description": "Percentage برای درصدی یا FixedAmount برای مبلغ ثابت به تومان" },
                    "value": { "type": "number", "description": "مقدار تخفیف (مثلاً 15 برای ۱۵ درصد یا 50000 برای ۵۰ هزار تومان)" },
                    "maxDiscountAmount": { "type": "number", "description": "سقف مبلغ تخفیف به تومان (اختیاری)" },
                    "minCartAmount": { "type": "number", "description": "حداقل مبلغ سبد خرید به تومان (اختیاری)" },
                    "maxTotalUses": { "type": "integer", "description": "حداکثر تعداد کل استفاده (اختیاری)" },
                    "maxUsesPerCustomer": { "type": "integer", "description": "حداکثر تعداد استفاده برای هر مشتری (اختیاری)" },
                    "validDays": { "type": "integer", "description": "تعداد روز اعتبار از لحظه ثبت (اختیاری)" },
                    "description": { "type": "string", "description": "توضیحات اختیاری" },
                    "isActive": { "type": "boolean", "description": "فعال باشد؟ (پیش‌فرض true)" }
                  },
                  "required": ["name", "value"]
                }
                """)),
        ];
    }

    private static string RequireString(JsonElement args, string prop, string errorMessage)
    {
        var value = ReadOptionalString(args, prop);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException(errorMessage);
        }

        return value.Trim();
    }

    private static string? ReadOptionalString(JsonElement args, string prop)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(prop, out var el))
        {
            return null;
        }

        return el.ValueKind == JsonValueKind.String ? el.GetString() : null;
    }

    private static Guid? ReadOptionalGuid(JsonElement args, string prop)
    {
        var raw = ReadOptionalString(args, prop);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static bool? ReadOptionalBool(JsonElement args, string prop)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(prop, out var el))
        {
            return null;
        }

        return el.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(el.GetString(), out var parsed) => parsed,
            _ => null,
        };
    }

    private static int? ReadOptionalInt(JsonElement args, string prop)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(prop, out var el))
        {
            return null;
        }

        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var val))
        {
            return val;
        }

        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static decimal? ReadOptionalDecimal(JsonElement args, string prop)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(prop, out var el))
        {
            return null;
        }

        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var val))
        {
            return val;
        }

        if (el.ValueKind == JsonValueKind.String && decimal.TryParse(el.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static IReadOnlyList<string> ReadOptionalStringList(JsonElement args, string prop)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        return el.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()?.Trim() ?? string.Empty)
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToList();
    }

    private static void ValidateNonNegative(decimal? value, string label)
    {
        if (value is < 0)
        {
            throw new DomainException($"{label} نمی‌تواند منفی باشد.");
        }
    }

    private static string FormatToman(decimal amount) =>
        $"{amount:N0} تومان";

    private static string MaskSecret(string? secret)
    {
        var trimmed = (secret ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return string.Empty;
        }

        if (trimmed.Length <= 8)
        {
            return new string('•', trimmed.Length);
        }

        return $"{trimmed[..4]}••••{trimmed[^4..]}";
    }

    private static string GenerateSlug(string input)
    {
        var ascii = new string(input
            .ToLowerInvariant()
            .Select(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ? c : '-')
            .ToArray())
            .Trim('-');

        while (ascii.Contains("--", StringComparison.Ordinal))
        {
            ascii = ascii.Replace("--", "-", StringComparison.Ordinal);
        }

        return string.IsNullOrWhiteSpace(ascii)
            ? $"cat-{Guid.NewGuid():N}"[..12]
            : ascii;
    }

    private static bool IsLocalEndpoint(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.IsLoopback
            || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Host, "host.docker.internal", StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Host, "ollama", StringComparison.OrdinalIgnoreCase));

    private sealed record CreateCategoryProposalArgs(
        string Name,
        string Slug,
        int DisplayOrder,
        bool IsActive);

    private sealed record CreateMenuItemProposalArgs(
        Guid CategoryId,
        string PersianName,
        string EnglishName,
        string Description,
        decimal? Price,
        decimal? SpecialOfferPrice,
        decimal? SmallPrice,
        decimal? MediumPrice,
        decimal? LargePrice,
        int? PreparingDurationMinutes,
        int? Calories,
        string? Volume,
        string? Badge,
        bool Featured,
        bool IsActive,
        bool IsOrderable,
        bool ShowInPublicMenu,
        string ShortLabel,
        IReadOnlyList<string>? Tags);

    private sealed record UpdateMenuItemProposalArgs(
        Guid MenuItemId,
        string? PersianName,
        string? EnglishName,
        string? Description,
        decimal? Price,
        decimal? SpecialOfferPrice,
        bool? IsActive,
        bool? IsOrderable,
        bool? ShowInPublicMenu,
        bool? Featured,
        string? Badge);

    private sealed record CreateDiscountProposalArgs(
        string Name,
        string? Description,
        string? Code,
        DiscountValueKind ValueKind,
        decimal Value,
        decimal? MaxDiscountAmount,
        decimal MinCartAmount,
        DateTimeOffset? StartsAt,
        DateTimeOffset? EndsAt,
        bool IsActive,
        int? MaxTotalUses,
        int? MaxUsesPerCustomer);
}
