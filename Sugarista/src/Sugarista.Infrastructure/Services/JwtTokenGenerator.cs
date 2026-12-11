using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Auth;

namespace Sugarista.Infrastructure.Services;

public class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly JwtOptions _jwtOptions;
    private readonly ITenantContext? _tenantContext;

    public JwtTokenGenerator(IOptions<JwtOptions> jwtOptions, ITenantContext? tenantContext = null)
    {
        _jwtOptions = jwtOptions.Value;
        _tenantContext = tenantContext;
    }

    public string GenerateToken(AdminUser user, IReadOnlyCollection<string> permissions)
    {
        var effectivePermissions = user.IsSuperAdmin
            ? AdminPermissions.AllKeys.ToList()
            : permissions.Distinct(StringComparer.Ordinal).ToList();

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role),
            new("display_name", user.DisplayName),
            new(AdminPermissions.SuperAdminClaimType, user.IsSuperAdmin.ToString()),
        };

        if (_tenantContext is not null)
        {
            claims.Add(new Claim(TenantClaimTypes.TenantId, _tenantContext.Current.Id.ToString()));
            claims.Add(new Claim(TenantClaimTypes.TenantSlug, _tenantContext.Current.Slug));
        }

        claims.AddRange(
            effectivePermissions.Select(permission => new Claim(AdminPermissions.ClaimType, permission)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var expirationMinutes = _jwtOptions.ExpirationMinutes > 120
            ? _jwtOptions.ExpirationMinutes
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
