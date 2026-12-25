using System.Collections.Concurrent;
using Sugarista.Application.AiAgent;

namespace Sugarista.Infrastructure.AiAgent;

/// <summary>
/// Server-side store for staged AI Agent write proposals.
/// Guarantees single-owner access, strict TTL expiration (15 minutes),
/// and atomic single-use execution so no proposal can ever be replayed
/// or executed by a different user.
/// </summary>
public sealed class AiAgentActionStore : IAiAgentActionStore
{
    private readonly ConcurrentDictionary<Guid, AiAgentPendingProposalRecord> _proposals = new();
    private readonly object _stateLock = new();

    public AiAgentPendingProposalRecord Add(AiAgentPendingProposalRecord proposal)
    {
        PruneOld(DateTimeOffset.UtcNow);
        _proposals[proposal.ProposalId] = proposal;
        return proposal;
    }

    public IReadOnlyList<AiAgentPendingProposalRecord> ListForUser(string userId, DateTimeOffset nowUtc)
    {
        PruneOld(nowUtc);
        return _proposals.Values
            .Where(p => string.Equals(p.OwnerUserId, userId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.CreatedAtUtc)
            .Take(30)
            .ToList();
    }

    public AiAgentPendingProposalRecord? Get(Guid proposalId) =>
        _proposals.TryGetValue(proposalId, out var proposal) ? proposal : null;

    public (bool Acquired, string? ErrorMessage, AiAgentPendingProposalRecord? Proposal) TryBeginExecution(
        Guid proposalId,
        string userId,
        DateTimeOffset nowUtc)
    {
        lock (_stateLock)
        {
            if (!_proposals.TryGetValue(proposalId, out var proposal))
            {
                return (false, "پیشنهاد مورد نظر یافت نشد یا منقضی شده است.", null);
            }

            if (!string.Equals(proposal.OwnerUserId, userId, StringComparison.OrdinalIgnoreCase))
            {
                return (false, "فقط کاربری که این پیشنهاد برای او ساخته شده مجاز به تأیید آن است.", proposal);
            }

            if (proposal.Status == "Executed")
            {
                return (false, "این پیشنهاد قبلاً اجرا شده است.", proposal);
            }

            if (proposal.Status == "Rejected")
            {
                return (false, "این پیشنهاد قبلاً رد شده است.", proposal);
            }

            if (proposal.Status == "Executing")
            {
                return (false, "این پیشنهاد هم‌اکنون در حال اجرا است.", proposal);
            }

            if (nowUtc >= proposal.ExpiresAtUtc)
            {
                proposal.Status = "Expired";
                return (false, "مهلت تأیید این پیشنهاد (۱۵ دقیقه) به پایان رسیده است. لطفاً دوباره از ایجنت درخواست کنید.", proposal);
            }

            if (proposal.Status != "Pending")
            {
                return (false, $"وضعیت فعلی پیشنهاد ({proposal.Status}) قابل اجرا نیست.", proposal);
            }

            proposal.Status = "Executing";
            return (true, null, proposal);
        }
    }

    public void CompleteExecution(Guid proposalId, bool succeeded, string message, Guid? entityId = null)
    {
        lock (_stateLock)
        {
            if (!_proposals.TryGetValue(proposalId, out var proposal))
            {
                return;
            }

            proposal.Status = succeeded ? "Executed" : "Failed";
            proposal.ExecutionMessage = message;
            proposal.CreatedEntityId = entityId;
        }
    }

    public (bool Rejected, string? ErrorMessage, AiAgentPendingProposalRecord? Proposal) TryReject(
        Guid proposalId,
        string userId,
        DateTimeOffset nowUtc)
    {
        lock (_stateLock)
        {
            if (!_proposals.TryGetValue(proposalId, out var proposal))
            {
                return (false, "پیشنهاد مورد نظر یافت نشد.", null);
            }

            if (!string.Equals(proposal.OwnerUserId, userId, StringComparison.OrdinalIgnoreCase))
            {
                return (false, "فقط کاربری که این پیشنهاد برای او ساخته شده مجاز به رد کردن آن است.", proposal);
            }

            if (proposal.Status != "Pending")
            {
                return (false, $"این پیشنهاد دیگر در حالت انتظار نیست ({proposal.Status}).", proposal);
            }

            if (nowUtc >= proposal.ExpiresAtUtc)
            {
                proposal.Status = "Expired";
                return (false, "مهلت این پیشنهاد قبلاً منقضی شده است.", proposal);
            }

            proposal.Status = "Rejected";
            proposal.ExecutionMessage = "توسط کاربر رد شد.";
            return (true, null, proposal);
        }
    }

    private void PruneOld(DateTimeOffset nowUtc)
    {
        var cutoff = nowUtc.AddHours(-4);
        foreach (var (id, item) in _proposals)
        {
            if (item.CreatedAtUtc < cutoff)
            {
                _proposals.TryRemove(id, out _);
            }
        }
    }
}
