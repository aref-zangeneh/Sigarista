namespace Sugarista.Domain.Common;

/// <summary>
/// Masks the middle digits of customer phone numbers for staff accounts
/// that do not hold the <c>admin.customers.view-phone</c> permission.
/// Example: <c>09123456789</c> → <c>0912***6789</c>.
/// </summary>
public static class PhoneMaskingHelper
{
    public static string MaskMiddle(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return phone ?? string.Empty;
        }

        var trimmed = phone.Trim();
        var len = trimmed.Length;

        if (len >= 10)
        {
            var prefix = trimmed[..4];
            var suffix = trimmed[^4..];
            var starCount = Math.Max(3, len - 8);
            return $"{prefix}{new string('*', starCount)}{suffix}";
        }

        if (len >= 6)
        {
            return $"{trimmed[..2]}***{trimmed[^2..]}";
        }

        if (len >= 3)
        {
            return $"{trimmed[0]}***{trimmed[^1]}";
        }

        return "***";
    }
}
