namespace Sugarista.Infrastructure.Auth;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>Default admin session lifetime: 12 hours (720 minutes — full cafe shift).</summary>
    public const int DefaultExpirationMinutes = 12 * 60;

    /// <summary>Minimum allowed configured JWT lifetime (15 minutes).</summary>
    public const int MinExpirationMinutes = 15;

    /// <summary>Maximum allowed configured JWT lifetime (7 days).</summary>
    public const int MaxExpirationMinutes = 7 * 24 * 60;

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public string SigningKey { get; set; } = string.Empty;

    public int ExpirationMinutes { get; set; } = DefaultExpirationMinutes;
}
