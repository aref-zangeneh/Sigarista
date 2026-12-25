using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Sugarista.Application.AiAgent;
using Sugarista.Application.Categories.Commands.UpsertCategory;
using Sugarista.Application.Categories.Queries.GetAdminCategoryOptions;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Models;
using Sugarista.Application.Customers.Queries.GetAdminCustomers;
using Sugarista.Application.MenuItems.Commands.UpsertMenuItem;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Exceptions;
using Sugarista.Infrastructure.AiAgent;

namespace Sugarista.Infrastructure.UnitTests.AiAgent;

public sealed class AiAgentSecurityAndServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"sgr-ai-agent-{Guid.NewGuid():N}");
    private readonly IDataProtectionProvider _dataProtection;

    public AiAgentSecurityAndServiceTests()
    {
        Directory.CreateDirectory(_tempDir);
        _dataProtection = new ServiceCollection()
            .AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(_tempDir))
            .SetApplicationName("Sugarista.AiAgent.Tests")
            .Services
            .BuildServiceProvider()
            .GetRequiredService<IDataProtectionProvider>();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // best effort
        }
    }

    // ── 1. Dynamic Scope Policy & RBAC Intersection ────────────────────────

    [Fact]
    public void PolicyEvaluator_DefaultScopes_DenyAllWriteScopesAndCustomers()
    {
        var defaults = AiAgentScopeCatalog.CreateDefaultMap();

        Assert.False(defaults[AiAgentScopeCatalog.CategoriesWrite]);
        Assert.False(defaults[AiAgentScopeCatalog.MenuItemsWrite]);
        Assert.False(defaults[AiAgentScopeCatalog.DiscountsWrite]);
        Assert.False(defaults[AiAgentScopeCatalog.CustomersRead]);

        Assert.True(defaults[AiAgentScopeCatalog.CategoriesRead]);
        Assert.True(defaults[AiAgentScopeCatalog.MenuItemsRead]);
        Assert.True(defaults[AiAgentScopeCatalog.AnalyticsRead]);
        Assert.True(defaults[AiAgentScopeCatalog.InventoryRead]);
    }

    [Fact]
    public void PolicyEvaluator_KillSwitchOff_BlocksEvenSuperAdmin()
    {
        var evaluator = new AiAgentPolicyEvaluator();
        var settings = new AiAgentRuntimeSettings
        {
            Enabled = false,
            EnabledScopes = new Dictionary<string, bool> { [AiAgentScopeCatalog.CategoriesRead] = true },
        };
        var superAdmin = new FakeCurrentUser("admin-1", isSuperAdmin: true);

        var (allowed, reason) = evaluator.EvaluateToolAccess(
            settings,
            superAdmin,
            AiAgentScopeCatalog.CategoriesRead,
            AdminPermissions.Categories.View);

        Assert.False(allowed);
        Assert.Contains("غیرفعال", reason);
    }

    [Fact]
    public void PolicyEvaluator_DisabledScope_BlocksEvenSuperAdmin()
    {
        var evaluator = new AiAgentPolicyEvaluator();
        var settings = new AiAgentRuntimeSettings
        {
            Enabled = true,
            EnabledScopes = new Dictionary<string, bool> { [AiAgentScopeCatalog.MenuItemsWrite] = false },
        };
        var superAdmin = new FakeCurrentUser("admin-1", isSuperAdmin: true);

        var (allowed, reason) = evaluator.EvaluateToolAccess(
            settings,
            superAdmin,
            AiAgentScopeCatalog.MenuItemsWrite,
            AdminPermissions.MenuItems.Create);

        Assert.False(allowed);
        Assert.Contains("غیرفعال", reason);
    }

    [Fact]
    public void PolicyEvaluator_EnabledScope_StillBlocksUserWithoutRbacPermission()
    {
        var evaluator = new AiAgentPolicyEvaluator();
        var settings = new AiAgentRuntimeSettings
        {
            Enabled = true,
            EnabledScopes = new Dictionary<string, bool> { [AiAgentScopeCatalog.MenuItemsWrite] = true },
        };
        var barista = new FakeCurrentUser(
            "barista-1",
            isSuperAdmin: false,
            permissions: [AdminPermissions.AiAgent.Use, AdminPermissions.MenuItems.View]);

        var (allowed, reason) = evaluator.EvaluateToolAccess(
            settings,
            barista,
            AiAgentScopeCatalog.MenuItemsWrite,
            AdminPermissions.MenuItems.Create);

        Assert.False(allowed);
        Assert.Contains(AdminPermissions.MenuItems.Create, reason);
    }

    [Fact]
    public void PolicyEvaluator_ValidatesProxyUrlsAndRejectsRawHysteria2SchemeWithHelpfulHint()
    {
        var evaluator = new AiAgentPolicyEvaluator();

        Assert.True(evaluator.ValidateProxyUrl(string.Empty).Valid);
        Assert.True(evaluator.ValidateProxyUrl("socks5://127.0.0.1:10808").Valid);
        Assert.True(evaluator.ValidateProxyUrl("socks5h://hysteria-proxy:10808").Valid);
        Assert.True(evaluator.ValidateProxyUrl("http://127.0.0.1:10809").Valid);

        var hy2 = evaluator.ValidateProxyUrl("hysteria2://pass@1.2.3.4:443");
        Assert.False(hy2.Valid);
        Assert.Contains("SOCKS5", hy2.ErrorMessage);

        var badScheme = evaluator.ValidateProxyUrl("ftp://127.0.0.1:21");
        Assert.False(badScheme.Valid);

        var missingPort = evaluator.ValidateProxyUrl("socks5://127.0.0.1");
        Assert.False(missingPort.Valid);
    }

    // ── 2. Encrypted Settings Store ────────────────────────────────────────

    [Fact]
    public async Task SettingsStore_EncryptsApiKeyAndProxyPasswordOnDisk()
    {
        var filePath = Path.Combine(_tempDir, "ai-agent-settings.json");
        var store = new AiAgentSettingsStore(filePath, _dataProtection, NullLogger<AiAgentSettingsStore>.Instance);

        const string secretApiKey = "AIzaSySuperSecretTestKey987654321";
        const string secretProxyPass = "MyProxyPass!2026";

        await store.SaveAsync(new AiAgentRuntimeSettings
        {
            Enabled = true,
            Provider = AiAgentProviders.Gemini,
            Model = "gemini-2.5-flash",
            ApiKey = secretApiKey,
            ProxyEnabled = true,
            ProxyUrl = "socks5://127.0.0.1:10808",
            ProxyUsername = "cafe",
            ProxyPassword = secretProxyPass,
            EnabledScopes = new Dictionary<string, bool> { [AiAgentScopeCatalog.MenuItemsWrite] = true },
        });

        var rawDiskJson = await File.ReadAllTextAsync(filePath);
        Assert.DoesNotContain(secretApiKey, rawDiskJson, StringComparison.Ordinal);
        Assert.DoesNotContain(secretProxyPass, rawDiskJson, StringComparison.Ordinal);

        var loaded = await store.GetAsync();
        Assert.Equal(secretApiKey, loaded.ApiKey);
        Assert.Equal(secretProxyPass, loaded.ProxyPassword);
        Assert.True(loaded.ProxyEnabled);
        Assert.True(loaded.EnabledScopes[AiAgentScopeCatalog.MenuItemsWrite]);
    }

    // ── 3. Human-in-the-Loop End-to-End Flow & Security Boundaries ─────────

    [Fact]
    public async Task ChatAndApprove_WriteToolStagesProposal_NeverMutatesUntilUserConfirms()
    {
        var categoryId = Guid.NewGuid();
        var createdMenuItemId = Guid.NewGuid();
        var clock = new FakeDateTime(new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero));
        var user = new FakeCurrentUser("admin-1", isSuperAdmin: true);
        var mediator = new FakeSender(categoryId, createdMenuItemId);
        var llm = new ScriptedLlmClient(
            // Step 1: LLM reads categories first
            new AiLlmCompletionResult(
                null,
                [new AiLlmToolCall("c1", "list_categories", "{}")],
                ProxyUsed: true,
                EndpointHost: "generativelanguage.googleapis.com"),
            // Step 2: LLM proposes creating a new menu item
            new AiLlmCompletionResult(
                null,
                [
                    new AiLlmToolCall(
                        "c2",
                        "propose_create_menu_item",
                        JsonSerializer.Serialize(new
                        {
                            persianName = "آیس لاته پسته",
                            englishName = "Pistachio Iced Latte",
                            categoryId = categoryId.ToString(),
                            price = 285000,
                            description = "اسپرسو دبل با شیر سرد و کرم پسته طبیعی",
                        })),
                ],
                ProxyUsed: true,
                EndpointHost: "generativelanguage.googleapis.com"),
            // Step 3: LLM replies asking user to confirm the card
            new AiLlmCompletionResult(
                "پیشنهاد ساخت آیس لاته پسته آماده شد. لطفاً کارت زیر را تأیید کنید.",
                Array.Empty<AiLlmToolCall>(),
                ProxyUsed: true,
                EndpointHost: "generativelanguage.googleapis.com"));

        var (service, settingsStore, _, auditStore) = BuildService(user, mediator, llm, clock);
        await settingsStore.SaveAsync(new AiAgentRuntimeSettings
        {
            Enabled = true,
            ApiKey = "test-key",
            ProxyEnabled = true,
            ProxyUrl = "socks5://127.0.0.1:10808",
            EnabledScopes = new Dictionary<string, bool>
            {
                [AiAgentScopeCatalog.CategoriesRead] = true,
                [AiAgentScopeCatalog.MenuItemsWrite] = true,
            },
        });

        // Act 1: Run chat — MUST NOT execute UpsertMenuItemCommand!
        var chatResult = await service.ChatAsync(new AiAgentChatRequest("آیس لاته پسته ۲۸۵ هزار تومن بساز"));

        Assert.Empty(mediator.UpsertMenuItemCalls);
        Assert.Single(chatResult.PendingProposals);
        var proposal = chatResult.PendingProposals[0];
        Assert.Equal("Pending", proposal.Status);
        Assert.Equal("propose_create_menu_item", proposal.ToolName);
        Assert.Equal("/menu-items", proposal.TargetRoute);
        Assert.True(chatResult.ProxyUsed);

        // Act 2: User explicitly approves proposal — NOW MediatR runs!
        var decision = await service.ApproveProposalAsync(proposal.ProposalId);

        Assert.Equal("Executed", decision.Status);
        Assert.Equal(createdMenuItemId, decision.EntityId);
        Assert.Single(mediator.UpsertMenuItemCalls);
        Assert.Equal("آیس لاته پسته", mediator.UpsertMenuItemCalls[0].PersianName);
        Assert.Equal(285000m, mediator.UpsertMenuItemCalls[0].Price);
        Assert.Equal(categoryId, mediator.UpsertMenuItemCalls[0].CategoryId);

        // Act 3: Replay attack — second approval MUST fail!
        await Assert.ThrowsAsync<DomainException>(() => service.ApproveProposalAsync(proposal.ProposalId));
        Assert.Single(mediator.UpsertMenuItemCalls);

        // Verify audit trail recorded read, proposal, and approval
        var logs = auditStore.ListRecent(20);
        Assert.Contains(logs, l => l.ActionType == "tool_read" && l.ToolName == "list_categories");
        Assert.Contains(logs, l => l.ActionType == "proposal_created" && l.ToolName == "propose_create_menu_item");
        Assert.Contains(logs, l => l.ActionType == "proposal_executed" && l.Outcome == "Approved");
    }

    [Fact]
    public async Task ApproveProposal_WhenScopeDisabledAfterProposalCreated_BlocksExecution()
    {
        var clock = new FakeDateTime(new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero));
        var user = new FakeCurrentUser("admin-1", isSuperAdmin: true);
        var mediator = new FakeSender(Guid.NewGuid(), Guid.NewGuid());
        var llm = new ScriptedLlmClient(
            new AiLlmCompletionResult(
                null,
                [new AiLlmToolCall("c1", "propose_create_category", """{"name":"دمی","slug":"brewed"}""")],
                false,
                "host"),
            new AiLlmCompletionResult("آماده تأیید است.", Array.Empty<AiLlmToolCall>(), false, "host"));

        var (service, settingsStore, _, _) = BuildService(user, mediator, llm, clock);
        await settingsStore.SaveAsync(new AiAgentRuntimeSettings
        {
            Enabled = true,
            ApiKey = "test-key",
            EnabledScopes = new Dictionary<string, bool> { [AiAgentScopeCatalog.CategoriesWrite] = true },
        });

        var chatResult = await service.ChatAsync(new AiAgentChatRequest("دسته دمی بساز"));
        var proposalId = chatResult.PendingProposals[0].ProposalId;

        // Admin dynamically revokes CategoriesWrite BEFORE user clicks Approve!
        await settingsStore.SaveAsync(new AiAgentRuntimeSettings
        {
            Enabled = true,
            ApiKey = "test-key",
            EnabledScopes = new Dictionary<string, bool> { [AiAgentScopeCatalog.CategoriesWrite] = false },
        });

        await Assert.ThrowsAsync<DomainException>(() => service.ApproveProposalAsync(proposalId));
        Assert.Empty(mediator.UpsertCategoryCalls);
    }

    [Fact]
    public async Task ApproveProposal_CrossUserOrExpired_IsStrictlyRejected()
    {
        var clock = new FakeDateTime(new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero));
        var actionStore = new AiAgentActionStore();

        var proposal = actionStore.Add(new AiAgentPendingProposalRecord
        {
            OwnerUserId = "user-A",
            OwnerName = "User A",
            ToolName = "propose_create_category",
            ScopeId = AiAgentScopeCatalog.CategoriesWrite,
            RequiredPermission = AdminPermissions.Categories.Create,
            Title = "تست",
            Summary = "تست",
            TargetRoute = "/category",
            PreviewFields = [],
            ArgumentsJson = "{}",
            CreatedAtUtc = clock.UtcNow,
            ExpiresAtUtc = clock.UtcNow.AddMinutes(15),
        });

        // Different user tries to hijack proposal
        var crossUser = actionStore.TryBeginExecution(proposal.ProposalId, "user-B", clock.UtcNow);
        Assert.False(crossUser.Acquired);
        Assert.Contains("کاربری", crossUser.ErrorMessage);

        // Same user tries after 16 minutes (expired)
        clock.Advance(TimeSpan.FromMinutes(16));
        var expired = actionStore.TryBeginExecution(proposal.ProposalId, "user-A", clock.UtcNow);
        Assert.False(expired.Acquired);
        Assert.Contains("مهلت", expired.ErrorMessage);
    }

    [Fact]
    public async Task SearchCustomersTool_MasksPhoneNumbers_WhenUserLacksViewPhonePermission()
    {
        var clock = new FakeDateTime(new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero));
        var staffWithoutPhonePerm = new FakeCurrentUser(
            "staff-1",
            isSuperAdmin: false,
            permissions: [AdminPermissions.AiAgent.Use, AdminPermissions.Customers.View]);
        var mediator = new FakeSender(Guid.NewGuid(), Guid.NewGuid());
        var llm = new ScriptedLlmClient(
            new AiLlmCompletionResult(
                null,
                [new AiLlmToolCall("c1", "search_customers", """{"search":"علی"}""")],
                false,
                "host"),
            new AiLlmCompletionResult("نتیجه یافت شد.", Array.Empty<AiLlmToolCall>(), false, "host"));

        var (service, settingsStore, _, _) = BuildService(staffWithoutPhonePerm, mediator, llm, clock);
        await settingsStore.SaveAsync(new AiAgentRuntimeSettings
        {
            Enabled = true,
            ApiKey = "test-key",
            EnabledScopes = new Dictionary<string, bool> { [AiAgentScopeCatalog.CustomersRead] = true },
        });

        await service.ChatAsync(new AiAgentChatRequest("مشتری علی رو چک کن"));

        // Inspect exact tool payload passed back to LLM: raw phone MUST NOT appear!
        var toolMessage = llm.CapturedTurns
            .SelectMany(turn => turn)
            .First(m => m.Role == "tool" && m.ToolName == "search_customers");

        Assert.DoesNotContain("09123456789", toolMessage.Text!, StringComparison.Ordinal);
        Assert.Contains(Sugarista.Domain.Common.PhoneMaskingHelper.MaskMiddle("09123456789"), toolMessage.Text!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chat_BlockedToolHallucinatedByLlm_IsRejectedAndLogged()
    {
        var clock = new FakeDateTime(new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero));
        var user = new FakeCurrentUser("admin-1", isSuperAdmin: true);
        var mediator = new FakeSender(Guid.NewGuid(), Guid.NewGuid());
        var llm = new ScriptedLlmClient(
            // LLM ignores tool schema and tries to call disabled write tool anyway!
            new AiLlmCompletionResult(
                null,
                [new AiLlmToolCall("c1", "propose_create_category", """{"name":"هک"}""")],
                false,
                "host"),
            new AiLlmCompletionResult("این دسترسی غیرفعال است.", Array.Empty<AiLlmToolCall>(), false, "host"));

        var (service, settingsStore, _, auditStore) = BuildService(user, mediator, llm, clock);
        await settingsStore.SaveAsync(new AiAgentRuntimeSettings
        {
            Enabled = true,
            ApiKey = "test-key",
            EnabledScopes = new Dictionary<string, bool> { [AiAgentScopeCatalog.CategoriesWrite] = false },
        });

        var result = await service.ChatAsync(new AiAgentChatRequest("دسته جدید بساز"));

        Assert.Empty(result.PendingProposals);
        Assert.Single(result.ToolTraces);
        Assert.False(result.ToolTraces[0].Succeeded);
        Assert.Contains(auditStore.ListRecent(10), l => l.ActionType == "tool_blocked" && l.Outcome == "Blocked");
    }

    // ── Helpers / Fakes ────────────────────────────────────────────────────

    private (AiAgentService Service, AiAgentSettingsStore SettingsStore, AiAgentActionStore ActionStore, AiAgentAuditStore AuditStore)
        BuildService(
            FakeCurrentUser user,
            FakeSender mediator,
            ScriptedLlmClient llm,
            FakeDateTime clock)
    {
        var settingsStore = new AiAgentSettingsStore(
            Path.Combine(_tempDir, $"settings-{Guid.NewGuid():N}.json"),
            _dataProtection,
            NullLogger<AiAgentSettingsStore>.Instance);
        var actionStore = new AiAgentActionStore();
        var auditStore = new AiAgentAuditStore(
            Path.Combine(_tempDir, $"audit-{Guid.NewGuid():N}.jsonl"),
            new NoopAuditLog(),
            NullLogger<AiAgentAuditStore>.Instance);
        var evaluator = new AiAgentPolicyEvaluator();

        var service = new AiAgentService(
            settingsStore,
            actionStore,
            auditStore,
            evaluator,
            llm,
            mediator,
            dbContext: null!,
            user,
            clock,
            NullLogger<AiAgentService>.Instance);

        return (service, settingsStore, actionStore, auditStore);
    }

    private sealed class FakeCurrentUser : ICurrentUserService
    {
        private readonly HashSet<string> _permissions;

        public FakeCurrentUser(string userId, bool isSuperAdmin, IEnumerable<string>? permissions = null)
        {
            UserId = userId;
            IsSuperAdmin = isSuperAdmin;
            _permissions = new HashSet<string>(permissions ?? [], StringComparer.Ordinal);
        }

        public string? UserId { get; }
        public bool IsAuthenticated => !string.IsNullOrEmpty(UserId);
        public bool IsSuperAdmin { get; }
        public IReadOnlyCollection<string> Permissions => _permissions;
        public bool HasPermission(string permission) => IsSuperAdmin || _permissions.Contains(permission);
    }

    private sealed class FakeDateTime(DateTimeOffset start) : IDateTime
    {
        public DateTimeOffset UtcNow { get; private set; } = start;
        public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
    }

    private sealed class NoopAuditLog : IAuditLog
    {
        public void Write(string action, string? detail = null, object? data = null) { }
    }

    private sealed class ScriptedLlmClient(params AiLlmCompletionResult[] responses) : IAiAgentLlmClient
    {
        private readonly Queue<AiLlmCompletionResult> _queue = new(responses);
        public List<IReadOnlyList<AiLlmTurnMessage>> CapturedTurns { get; } = [];
        public List<IReadOnlyList<AiLlmToolSchema>> CapturedToolLists { get; } = [];

        public Task<AiLlmCompletionResult> CompleteAsync(
            AiAgentRuntimeSettings settings,
            string systemPrompt,
            IReadOnlyList<AiLlmTurnMessage> messages,
            IReadOnlyList<AiLlmToolSchema> tools,
            CancellationToken cancellationToken = default)
        {
            CapturedTurns.Add(messages.ToList());
            CapturedToolLists.Add(tools.ToList());
            return Task.FromResult(_queue.Dequeue());
        }

        public Task<AiAgentConnectionTestResultDto> TestConnectionAsync(
            AiAgentRuntimeSettings settings,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new AiAgentConnectionTestResultDto(true, "OK", settings.Provider, settings.Model, "host", settings.ProxyEnabled, 42));
    }

    private sealed class FakeSender(Guid sampleCategoryId, Guid createdMenuItemId) : ISender
    {
        public List<UpsertMenuItemCommand> UpsertMenuItemCalls { get; } = [];
        public List<UpsertCategoryCommand> UpsertCategoryCalls { get; } = [];

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is GetAdminCategoryOptionsQuery)
            {
                IReadOnlyCollection<AdminCategoryOptionDto> list =
                [
                    new AdminCategoryOptionDto(sampleCategoryId, "آیس کافی"),
                ];
                return Task.FromResult((TResponse)(object)list);
            }

            if (request is GetAdminCustomersQuery)
            {
                var page = new PaginatedList<AdminCustomerListItemDto>(
                    [
                        new AdminCustomerListItemDto(
                            Guid.NewGuid(),
                            "علی رضایی",
                            "09123456789",
                            null,
                            null,
                            "POS",
                            "POS",
                            true,
                            4,
                            3,
                            1200000m,
                            0m,
                            300000m,
                            null,
                            null,
                            50m,
                            350000m,
                            1,
                            null),
                    ],
                    1,
                    1,
                    15);
                return Task.FromResult((TResponse)(object)page);
            }

            if (request is UpsertMenuItemCommand menuCmd)
            {
                UpsertMenuItemCalls.Add(menuCmd);
                return Task.FromResult((TResponse)(object)createdMenuItemId);
            }

            if (request is UpsertCategoryCommand catCmd)
            {
                UpsertCategoryCalls.Add(catCmd);
                return Task.FromResult((TResponse)(object)Guid.NewGuid());
            }

            throw new NotSupportedException($"Unexpected request {request.GetType().Name}");
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest =>
            Task.CompletedTask;

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            Task.FromResult<object?>(null);

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();
    }
}
