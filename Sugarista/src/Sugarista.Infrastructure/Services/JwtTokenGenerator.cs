using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Auth;

namespace Sugarista.Infrastructure.Services;

public class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly JwtOptions _jwtOptions;

    public JwtTokenGenerator(IOptions<JwtOptions> jwtOptions)
    {
        _jwtOptions = jwtOptions.Value;
    }

    public string GenerateToken(AdminUser user, IReadOnlyCollection<string> permissions)
    {
        // Keep the JWT compact (~400 bytes) by storing only core identity + session version claims.
        // Putting 180+ permission strings into the JWT produces a >7 KB Set-Cookie header, which
        // overflows Nginx's default 4 KB proxy_buffer_size (causing 502 Bad Gateway on /api/auth/login)
        // and exceeds the RFC 6265 4096-byte browser cookie limit. Authoritative permissions are
        // hydrated server-side from AdminSessionValidationService (15s cache) during OnTokenValidated,
        // while LoginAdminResultDto still returns the full permissions array in the JSON response body.
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role),
            new("display_name", user.DisplayName),
            new(AdminPermissions.SuperAdminClaimType, user.IsSuperAdmin.ToString()),
            new("ver", Math.Max(1, user.TokenVersion).ToString()),
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var expirationMinutes = _jwtOptions.ExpirationMinutes >= JwtOptions.MinExpirationMinutes
            ? Math.Min(_jwtOptions.ExpirationMinutes, JwtOptions.MaxExpirationMinutes)
            : JwtOptions.DefaultExpirationMinutes;

        var token = new JwtSecurityToken(
            issuer: _jwtOptions.Issuer,
            audience: _jwtOptions.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expirationMinutes),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
