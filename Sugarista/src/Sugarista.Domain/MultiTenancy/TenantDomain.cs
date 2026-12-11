using Sugarista.Domain.Common;

namespace Sugarista.Domain.MultiTenancy;

/// <summary>
/// Maps a subdomain (e.g. <c>cafex.sugarista.ir</c>) or custom domain
/// (e.g. <c>menu.cafex.ir</c>) to a specific <see cref="Tenant"/>.
/// </summary>
public sealed class TenantDomain : BaseEntity
{
    public Guid TenantId { get; private set; }
    public string Hostname { get; private set; } = string.Empty;
    public bool IsPrimary { get; private set; }
    public bool IsVerified { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public Tenant Tenant { get; private set; } = null!;

    private TenantDomain()
    {
    }

    public static TenantDomain Create(
        Guid tenantId,
        string hostname,
        bool isPrimary,
        bool isVerified,
        DateTime utcNow)
    {
        return new TenantDomain
        {
            TenantId = tenantId,
            Hostname = NormalizeHostname(hostname),
            IsPrimary = isPrimary,
            IsVerified = isVerified,
            CreatedAtUtc = utcNow,
        };
    }

    public void MarkVerified() => IsVerified = true;
    public void SetPrimary(bool isPrimary) => IsPrimary = isPrimary;

    public static string NormalizeHostname(string hostname)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostname);
        var trimmed = hostname.Trim().ToLowerInvariant();
        var colonIndex = trimmed.IndexOf(':');
        if (colonIndex > 0)
        {
            trimmed = trimmed[..colonIndex];
        }

        return trimmed.TrimEnd('.');
    }
}
