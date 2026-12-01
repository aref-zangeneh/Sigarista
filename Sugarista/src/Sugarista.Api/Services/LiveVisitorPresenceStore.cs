using System.Collections.Concurrent;

namespace Sugarista.Api.Services;

/// <summary>
/// Ultra-lightweight, zero-DB-overhead in-memory store for real-time website visitor presence.
/// Tracks both anonymous guests and logged-in customers (current page, viewing item, cart count/total,
/// device/OS/browser, screen size, referrer, IP, and session duration) with automatic 90s TTL eviction
/// and a hard 2,000-session cap so memory & CPU remain O(1) and negligible under load.
/// </summary>
public sealed class LiveVisitorPresenceStore
{
    private static readonly TimeSpan StaleThreshold = TimeSpan.FromSeconds(90);
    private const int MaxActiveVisitors = 2000;

    private readonly ConcurrentDictionary<string, LiveVisitorEntry> _visitors = new(StringComparer.Ordinal);
    private long _lastSweepTicks = DateTimeOffset.UtcNow.UtcTicks;

    public void RecordHeartbeat(VisitorHeartbeatInput input, string? ipAddress, string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(input.VisitorId))
        {
            return;
        }

        var id = Truncate(input.VisitorId.Trim(), 64)!;
        var now = DateTimeOffset.UtcNow;

        MaybeSweep(now);

        if (!_visitors.ContainsKey(id) && _visitors.Count >= MaxActiveVisitors)
        {
            // Evict oldest visitor to enforce strict memory ceiling.
            var oldest = _visitors.OrderBy(kv => kv.Value.LastSeenAt).FirstOrDefault();
            if (!string.IsNullOrEmpty(oldest.Key))
            {
                _visitors.TryRemove(oldest.Key, out _);
            }
        }

        var parsedUa = ParseUserAgent(userAgent);
        var cleanPath = Truncate(input.CurrentPath, 200) ?? "/";
        var cleanTitle = Truncate(input.PageTitle, 160);
        var cleanSection = Truncate(input.CurrentSection, 120);
        var cleanItem = Truncate(input.ViewingItemName, 160);
        var cleanCategory = Truncate(input.ActiveCategoryName, 120);
        var cleanCustomerName = Truncate(input.CustomerName, 120);
        var cleanCustomerPhone = Truncate(input.CustomerPhone, 32);
        var cleanScreen = Truncate(input.ScreenResolution, 32);
        var cleanReferrer = NormalizeReferrer(input.Referrer);
        var cleanIp = Truncate(ipAddress, 64);

        _visitors.AddOrUpdate(
            id,
            _ => new LiveVisitorEntry(
                VisitorId: id,
                FirstSeenAt: now,
                LastSeenAt: now,
                PageViewsCount: 1,
                CurrentPath: cleanPath,
                PageTitle: cleanTitle,
                CurrentSection: cleanSection,
                ViewingItemName: cleanItem,
                ActiveCategoryName: cleanCategory,
                CartItemCount: Math.Max(0, input.CartItemCount),
                CartTotal: Math.Max(0m, input.CartTotal),
                CustomerName: cleanCustomerName,
                CustomerPhone: cleanCustomerPhone,
                DeviceType: parsedUa.DeviceType,
                OsName: parsedUa.OsName,
                BrowserName: parsedUa.BrowserName,
                ScreenResolution: cleanScreen,
                Referrer: cleanReferrer,
                IpAddress: cleanIp),
            (_, existing) =>
            {
                var changedLocation =
                    !string.Equals(existing.CurrentPath, cleanPath, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(existing.ViewingItemName, cleanItem, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(existing.ActiveCategoryName, cleanCategory, StringComparison.OrdinalIgnoreCase);

                return existing with
                {
                    LastSeenAt = now,
                    PageViewsCount = changedLocation ? existing.PageViewsCount + 1 : existing.PageViewsCount,
                    CurrentPath = cleanPath,
                    PageTitle = cleanTitle ?? existing.PageTitle,
                    CurrentSection = cleanSection,
                    ViewingItemName = cleanItem,
                    ActiveCategoryName = cleanCategory,
                    CartItemCount = Math.Max(0, input.CartItemCount),
                    CartTotal = Math.Max(0m, input.CartTotal),
                    CustomerName = cleanCustomerName ?? existing.CustomerName,
                    CustomerPhone = cleanCustomerPhone ?? existing.CustomerPhone,
                    ScreenResolution = cleanScreen ?? existing.ScreenResolution,
                    Referrer = existing.Referrer ?? cleanReferrer,
                    IpAddress = cleanIp ?? existing.IpAddress,
                };
            });
    }

    public void RemoveVisitor(string? visitorId)
    {
        if (string.IsNullOrWhiteSpace(visitorId))
        {
            return;
        }

        _visitors.TryRemove(visitorId.Trim(), out _);
    }

    public LiveVisitorsSnapshotDto GetSnapshot()
    {
        var now = DateTimeOffset.UtcNow;
        SweepStale(now);

        var active = _visitors.Values
            .OrderByDescending(v => v.LastSeenAt)
            .Select(v => new LiveVisitorDto(
                VisitorId: v.VisitorId,
                IsLoggedIn: !string.IsNullOrWhiteSpace(v.CustomerPhone),
                CustomerName: v.CustomerName,
                CustomerPhone: v.CustomerPhone,
                CurrentPath: v.CurrentPath,
                PageTitle: v.PageTitle,
                CurrentSection: v.CurrentSection,
                ViewingItemName: v.ViewingItemName,
                ActiveCategoryName: v.ActiveCategoryName,
                CartItemCount: v.CartItemCount,
                CartTotal: v.CartTotal,
                DeviceType: v.DeviceType,
                OsName: v.OsName,
                BrowserName: v.BrowserName,
                ScreenResolution: v.ScreenResolution,
                Referrer: v.Referrer ?? "مستقیم",
                IpAddress: v.IpAddress,
                FirstSeenAt: v.FirstSeenAt,
                LastSeenAt: v.LastSeenAt,
                DurationSeconds: Math.Max(0, (int)(now - v.FirstSeenAt).TotalSeconds),
                PageViewsCount: v.PageViewsCount))
            .ToList();

        var topItems = active
            .Where(v => !string.IsNullOrWhiteSpace(v.ViewingItemName))
            .GroupBy(v => v.ViewingItemName!)
            .Select(g => new LiveTopViewingItemDto(g.Key, g.Count()))
            .OrderByDescending(x => x.ViewerCount)
            .Take(5)
            .ToList();

        return new LiveVisitorsSnapshotDto(
            Timestamp: now,
            OnlineCount: active.Count,
            LoggedInCount: active.Count(v => v.IsLoggedIn),
            AnonymousCount: active.Count(v => !v.IsLoggedIn),
            WithCartCount: active.Count(v => v.CartItemCount > 0),
            MobileCount: active.Count(v => v.DeviceType == "موبایل"),
            DesktopCount: active.Count(v => v.DeviceType == "دسکتاپ"),
            TabletCount: active.Count(v => v.DeviceType == "تبلت"),
            TopViewingItems: topItems,
            Visitors: active);
    }

    private void MaybeSweep(DateTimeOffset now)
    {
        var last = Interlocked.Read(ref _lastSweepTicks);
        if ((now.UtcTicks - last) < TimeSpan.FromSeconds(15).Ticks)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _lastSweepTicks, now.UtcTicks, last) == last)
        {
            SweepStale(now);
        }
    }

    private void SweepStale(DateTimeOffset now)
    {
        var cutoff = now - StaleThreshold;
        foreach (var kv in _visitors)
        {
            if (kv.Value.LastSeenAt < cutoff)
            {
                _visitors.TryRemove(kv.Key, out _);
            }
        }
    }

    private static (string DeviceType, string OsName, string BrowserName) ParseUserAgent(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua))
        {
            return ("نامشخص", "نامشخص", "نامشخص");
        }

        var s = ua;
        var device =
            s.Contains("iPad", StringComparison.OrdinalIgnoreCase) || s.Contains("Tablet", StringComparison.OrdinalIgnoreCase)
                ? "تبلت"
                : s.Contains("Mobile", StringComparison.OrdinalIgnoreCase) || s.Contains("Android", StringComparison.OrdinalIgnoreCase) || s.Contains("iPhone", StringComparison.OrdinalIgnoreCase)
                    ? "موبایل"
                    : "دسکتاپ";

        var os =
            s.Contains("iPhone", StringComparison.OrdinalIgnoreCase) || s.Contains("iPad", StringComparison.OrdinalIgnoreCase) || s.Contains("iOS", StringComparison.OrdinalIgnoreCase)
                ? "iOS"
                : s.Contains("Android", StringComparison.OrdinalIgnoreCase)
                    ? "Android"
                    : s.Contains("Mac OS X", StringComparison.OrdinalIgnoreCase) || s.Contains("Macintosh", StringComparison.OrdinalIgnoreCase)
                        ? "macOS"
                        : s.Contains("Windows", StringComparison.OrdinalIgnoreCase)
                            ? "Windows"
                            : s.Contains("Linux", StringComparison.OrdinalIgnoreCase)
                                ? "Linux"
                                : "سایر";

        var browser =
            s.Contains("Edg/", StringComparison.OrdinalIgnoreCase)
                ? "Edge"
                : s.Contains("OPR/", StringComparison.OrdinalIgnoreCase) || s.Contains("Opera", StringComparison.OrdinalIgnoreCase)
                    ? "Opera"
                    : s.Contains("Firefox/", StringComparison.OrdinalIgnoreCase) || s.Contains("FxiOS", StringComparison.OrdinalIgnoreCase)
                        ? "Firefox"
                        : s.Contains("Chrome/", StringComparison.OrdinalIgnoreCase) || s.Contains("CriOS", StringComparison.OrdinalIgnoreCase)
                            ? "Chrome"
                            : s.Contains("Safari/", StringComparison.OrdinalIgnoreCase)
                                ? "Safari"
                                : "سایر";

        return (device, os, browser);
    }

    private static string? NormalizeReferrer(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri))
        {
            var host = uri.Host.ToLowerInvariant();
            if (host.Contains("instagram")) return "اینستاگرام";
            if (host.Contains("google")) return "گوگل";
            if (host.Contains("t.me") || host.Contains("telegram")) return "تلگرام";
            if (host.Contains("whatsapp")) return "واتساپ";
            return Truncate(host, 80);
        }

        return Truncate(raw, 80);
    }

    private static string? Truncate(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length > maxLen ? trimmed[..maxLen] : trimmed;
    }

    private sealed record LiveVisitorEntry(
        string VisitorId,
        DateTimeOffset FirstSeenAt,
        DateTimeOffset LastSeenAt,
        int PageViewsCount,
        string CurrentPath,
        string? PageTitle,
        string? CurrentSection,
        string? ViewingItemName,
        string? ActiveCategoryName,
        int CartItemCount,
        decimal CartTotal,
        string? CustomerName,
        string? CustomerPhone,
        string DeviceType,
        string OsName,
        string BrowserName,
        string? ScreenResolution,
        string? Referrer,
        string? IpAddress);
}

public record VisitorHeartbeatInput(
    string VisitorId,
    string? CurrentPath = null,
    string? PageTitle = null,
    string? CurrentSection = null,
    string? ViewingItemName = null,
    string? ActiveCategoryName = null,
    int CartItemCount = 0,
    decimal CartTotal = 0m,
    string? CustomerName = null,
    string? CustomerPhone = null,
    string? ScreenResolution = null,
    string? Referrer = null);

public record LiveTopViewingItemDto(string ItemName, int ViewerCount);

public record LiveVisitorDto(
    string VisitorId,
    bool IsLoggedIn,
    string? CustomerName,
    string? CustomerPhone,
    string CurrentPath,
    string? PageTitle,
    string? CurrentSection,
    string? ViewingItemName,
    string? ActiveCategoryName,
    int CartItemCount,
    decimal CartTotal,
    string DeviceType,
    string OsName,
    string BrowserName,
    string? ScreenResolution,
    string Referrer,
    string? IpAddress,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt,
    int DurationSeconds,
    int PageViewsCount);

public record LiveVisitorsSnapshotDto(
    DateTimeOffset Timestamp,
    int OnlineCount,
    int LoggedInCount,
    int AnonymousCount,
    int WithCartCount,
    int MobileCount,
    int DesktopCount,
    int TabletCount,
    IReadOnlyList<LiveTopViewingItemDto> TopViewingItems,
    IReadOnlyList<LiveVisitorDto> Visitors);
