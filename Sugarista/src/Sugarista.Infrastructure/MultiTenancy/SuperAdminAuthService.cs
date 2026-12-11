using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.Auth;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Independent authentication service for Platform SuperAdmins managing the
/// SaaS Control Plane (<c>/api/superadmin/*</c>). Uses a dedicated claim
/// (<c>platform_superadmin = "true"</c>) that regular tenant admins never receive.
/// </summary>
public sealed class SuperAdminAuthService
{
    public const string SuperAdminClaimType = "platform_superadmin";

    private readonly MasterDbContext _masterDb;
    private readonly JwtOptions _jwtOptions;
    private readonly PasswordHasher<SuperAdminUser> _passwordHasher = new();

    public SuperAdminAuthService(
        MasterDbContext masterDb,
        IOptions<JwtOptions> jwtOptions)
    {
        _masterDb = masterDb;
        _jwtOptions = jwtOptions.Value;
    }

    public string HashPassword(SuperAdminUser user, string password)
        => _passwordHasher.HashPassword(user, password);

    public bool VerifyPassword(SuperAdminUser user, string password)
        => _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password)
            is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;

    public async Task<SuperAdminLoginResult?> LoginAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return null;
        }

        var normalized = username.Trim().ToLowerInvariant();
        var user = await _masterDb.SuperAdminUsers
            .FirstOrDefaultAsync(u => u.Username == normalized && u.IsActive, cancellationToken);

        if (user is null || !VerifyPassword(user, password))
        {
            return null;
        }

        user.RecordLogin(DateTime.UtcNow);
        await _masterDb.SaveChangesAsync(cancellationToken);

        var token = GenerateToken(user);
        return new SuperAdminLoginResult(token, user.Id, user.Username, user.DisplayName);
    }

    public string GenerateToken(SuperAdminUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new("display_name", user.DisplayName),
            new(SuperAdminClaimType, "true"),
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _jwtOptions.Issuer,
            audience: _jwtOptions.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(12),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

public sealed record SuperAdminLoginResult(
    string Token,
    Guid Id,
    string Username,
    string DisplayName);
