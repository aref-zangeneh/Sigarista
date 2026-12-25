using Sugarista.Application.Common.Interfaces;

namespace Sugarista.Application.AiAgent;

public interface IAiAgentSettingsStore
{
    Task<AiAgentRuntimeSettings> GetAsync(CancellationToken cancellationToken = default);

    Task<AiAgentRuntimeSettings> SaveAsync(
        AiAgentRuntimeSettings settings,
        CancellationToken cancellationToken = default);
}

public interface IAiAgentActionStore
{
    AiAgentPendingProposalRecord Add(AiAgentPendingProposalRecord proposal);

    IReadOnlyList<AiAgentPendingProposalRecord> ListForUser(string userId, DateTimeOffset nowUtc);

    AiAgentPendingProposalRecord? Get(Guid proposalId);

    /// <summary>
    /// Atomically transitions a Pending proposal owned by <paramref name="userId"/>
    /// into Executing (preventing replay / double execution).
    /// </summary>
    (bool Acquired, string? ErrorMessage, AiAgentPendingProposalRecord? Proposal) TryBeginExecution(
        Guid proposalId,
        string userId,
        DateTimeOffset nowUtc);

    void CompleteExecution(Guid proposalId, bool succeeded, string message, Guid? entityId = null);

    (bool Rejected, string? ErrorMessage, AiAgentPendingProposalRecord? Proposal) TryReject(
        Guid proposalId,
        string userId,
        DateTimeOffset nowUtc);
}

public interface IAiAgentAuditStore
{
    void Record(AiAgentAuditEntryDto entry);

    IReadOnlyList<AiAgentAuditEntryDto> ListRecent(int limit = 100);
}

public interface IAiAgentPolicyEvaluator
{
    IReadOnlyList<AiAgentScopeStatusDto> EvaluateAllScopes(
        AiAgentRuntimeSettings settings,
        ICurrentUserService currentUser);

    (bool Allowed, string? DenialReason) EvaluateToolAccess(
        AiAgentRuntimeSettings settings,
        ICurrentUserService currentUser,
        string scopeId,
        string requiredPermission);

    IReadOnlyList<AiLlmToolSchema> FilterAllowedTools(
        AiAgentRuntimeSettings settings,
        ICurrentUserService currentUser,
        IEnumerable<AiLlmToolSchema> allTools);

    (bool Valid, string? ErrorMessage) ValidateProxyUrl(string? proxyUrl);

    (bool Valid, string? ErrorMessage) ValidateCustomBaseUrl(string? baseUrl);

    string ResolveEffectiveBaseUrl(AiAgentRuntimeSettings settings);
}

public interface IAiAgentLlmClient
{
    Task<AiLlmCompletionResult> CompleteAsync(
        AiAgentRuntimeSettings settings,
        string systemPrompt,
        IReadOnlyList<AiLlmTurnMessage> messages,
        IReadOnlyList<AiLlmToolSchema> tools,
        CancellationToken cancellationToken = default);

    Task<AiAgentConnectionTestResultDto> TestConnectionAsync(
        AiAgentRuntimeSettings settings,
        CancellationToken cancellationToken = default);
}

public interface IAiAgentService
{
    Task<AiAgentQuickStatusDto> GetQuickStatusAsync(CancellationToken cancellationToken = default);

    Task<AiAgentSettingsDto> GetSettingsAsync(CancellationToken cancellationToken = default);

    Task<AiAgentSettingsDto> UpdateSettingsAsync(
        UpdateAiAgentSettingsRequest request,
        CancellationToken cancellationToken = default);

    Task<AiAgentSettingsDto> ToggleProxyAsync(
        bool proxyEnabled,
        CancellationToken cancellationToken = default);

    Task<AiAgentConnectionTestResultDto> TestConnectionAsync(CancellationToken cancellationToken = default);

    Task<AiAgentChatResponseDto> ChatAsync(
        AiAgentChatRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AiAgentPendingProposalDto>> ListPendingProposalsAsync(
        CancellationToken cancellationToken = default);

    Task<AiAgentProposalDecisionResultDto> ApproveProposalAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default);

    Task<AiAgentProposalDecisionResultDto> RejectProposalAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default);

    IReadOnlyList<AiAgentAuditEntryDto> GetAuditLogs(int limit = 100);
}
