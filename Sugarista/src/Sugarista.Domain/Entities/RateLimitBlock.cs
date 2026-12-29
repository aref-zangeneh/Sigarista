using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

/// <summary>
/// Persisted progressive rate-limit violation and block record.
/// Escalation ladder:
///   Strike 1 → 2 minutes
///   Strike 2 → 5 minutes
///   Strike 3 → 15 minutes
///   Strike 4 → 30 minutes
///   Strike 5 → 48 hours
///   Strike 6+ → Permanent block (until manually unblocked by an admin)
/// </summary>
public class RateLimitBlock : BaseAuditableEntity
{
    public static readonly TimeSpan[] EscalationDurations =
    [
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(48),
    ];

    /// <summary>
    /// If a client stays clean for 7 days after their last temporary violation,
    /// their strike counter resets so occasional cafe bursts never accumulate forever.
    /// Permanent blocks never auto-decay.
    /// </summary>
    public static readonly TimeSpan StrikeDecayWindow = TimeSpan.FromDays(7);

    private RateLimitBlock()
    {
    }

    public RateLimitBlock(string clientKey, string? subjectLabel = null)
    {
        if (string.IsNullOrWhiteSpace(clientKey))
        {
            throw new DomainException("Rate limit client key is required.");
        }

        ClientKey = clientKey.Trim().ToLowerInvariant();
        SubjectLabel = string.IsNullOrWhiteSpace(subjectLabel) ? null : subjectLabel.Trim();
    }

    /// <summary>Unique partition key, e.g. "ip:203.0.113.10" or "user:guid".</summary>
    public string ClientKey { get; private set; } = string.Empty;

    /// <summary>Optional human-readable label (username or IP) for the admin table.</summary>
    public string? SubjectLabel { get; private set; }

    /// <summary>Rate-limit policy that triggered the latest violation.</summary>
    public string PolicyName { get; private set; } = string.Empty;

    /// <summary>Consecutive strikes accumulated within the decay window.</summary>
    public int StrikeCount { get; private set; }

    /// <summary>UTC timestamp until which requests are blocked (null when permanent or unblocked).</summary>
    public DateTimeOffset? BlockedUntilUtc { get; private set; }

    /// <summary>True once the client exceeded the 48-hour stage (Strike 6+).</summary>
    public bool IsPermanent { get; private set; }

    public DateTimeOffset LastViolationAtUtc { get; private set; }

    public string? LastPath { get; private set; }

    public string? Reason { get; private set; }

    public bool IsCurrentlyBlocked(DateTimeOffset nowUtc) =>
        IsPermanent || (BlockedUntilUtc.HasValue && BlockedUntilUtc.Value > nowUtc);

    public TimeSpan? GetRemainingDuration(DateTimeOffset nowUtc)
    {
        if (IsPermanent)
        {
            return null;
        }

        if (!BlockedUntilUtc.HasValue || BlockedUntilUtc.Value <= nowUtc)
        {
            return TimeSpan.Zero;
        }

        return BlockedUntilUtc.Value - nowUtc;
    }

    /// <summary>
    /// Records a new rate-limit breach and advances the escalation ladder:
    /// 2m → 5m → 15m → 30m → 48h → Permanent.
    /// </summary>
    public void RecordViolation(
        string policyName,
        string? path,
        string? subjectLabel,
        DateTimeOffset nowUtc)
    {
        if (!string.IsNullOrWhiteSpace(subjectLabel))
        {
            SubjectLabel = subjectLabel.Trim();
        }

        PolicyName = string.IsNullOrWhiteSpace(policyName) ? "general" : policyName.Trim();
        LastPath = string.IsNullOrWhiteSpace(path)
            ? null
            : (path.Length > 200 ? path[..200] : path);

        if (IsPermanent)
        {
            LastViolationAtUtc = nowUtc;
            return;
        }

        // Decay old strikes if the client was clean long enough after their previous block expired.
        var referenceTime = BlockedUntilUtc.HasValue && BlockedUntilUtc.Value > LastViolationAtUtc
            ? BlockedUntilUtc.Value
            : LastViolationAtUtc;
        if (StrikeCount > 0 && referenceTime > DateTimeOffset.MinValue && nowUtc - referenceTime > StrikeDecayWindow)
        {
            StrikeCount = 0;
        }

        StrikeCount++;
        LastViolationAtUtc = nowUtc;

        var stageIndex = StrikeCount - 1;
        if (stageIndex < EscalationDurations.Length)
        {
            var duration = EscalationDurations[stageIndex];
            BlockedUntilUtc = nowUtc.Add(duration);
            IsPermanent = false;
            Reason = FormatStageReason(StrikeCount, duration);
        }
        else
        {
            BlockedUntilUtc = null;
            IsPermanent = true;
            Reason = $"مسدودیت دائمی پس از {StrikeCount} بار تخطی از محدودیت نرخ درخواست";
        }
    }

    public void Unblock()
    {
        StrikeCount = 0;
        BlockedUntilUtc = null;
        IsPermanent = false;
        Reason = "رفع مسدودیت توسط مدیر";
    }

    private static string FormatStageReason(int strike, TimeSpan duration)
    {
        if (duration.TotalHours >= 1)
        {
            return $"مرحله {strike}: مسدودیت موقت {(int)duration.TotalHours} ساعته به دلیل ارسال بیش از حد درخواست";
        }

        return $"مرحله {strike}: مسدودیت موقت {(int)duration.TotalMinutes} دقیقه‌ای به دلیل ارسال بیش از حد درخواست";
    }
}
