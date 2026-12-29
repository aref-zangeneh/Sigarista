using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Auth.Commands.LoginAdmin;
using Sugarista.Application.Common.Interfaces;

namespace Sugarista.Api.Controllers;

[Route("api/auth")]
[EnableRateLimiting("auth")]
public class AuthController : ApiControllerBase
{
    public const string AdminAuthCookieName = "sugarista_admin_token";

    private readonly IApplicationDbContext _dbContext;
    private readonly IAdminSessionValidationService _sessionValidator;

    public AuthController(
        IApplicationDbContext dbContext,
        IAdminSessionValidationService sessionValidator)
    {
        _dbContext = dbContext;
        _sessionValidator = sessionValidator;
    }

    [HttpPost("login")]
    public async Task<ActionResult<AdminLoginResultDto>> Login(
        [FromBody] LoginAdminCommand command,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(command, cancellationToken);

        DateTimeOffset? expiresAt = null;
        try
        {
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(result.Token);
            if (jwt.ValidTo > DateTime.MinValue)
            {
                expiresAt = new DateTimeOffset(DateTime.SpecifyKind(jwt.ValidTo, DateTimeKind.Utc));
            }
        }
        catch
        {
            // Keep session cookie if token parsing unexpectedly fails.
        }

        Response.Cookies.Append(AdminAuthCookieName, result.Token, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/api",
            IsEssential = true,
            Expires = expiresAt ?? DateTimeOffset.UtcNow.AddHours(12),
        });

        _sessionValidator.Invalidate(result.UserId);
        return Ok(result);
    }

    /// <summary>
    /// Revokes the active admin session server-side (increments TokenVersion and
    /// clears the HttpOnly auth cookie) so the logged-out JWT can no longer be reused.
    /// Remains [AllowAnonymous] so expired sessions can still clear their cookie cleanly.
    /// </summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        Response.Cookies.Delete(AdminAuthCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/api",
        });

        if (User.Identity?.IsAuthenticated == true &&
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            var user = await _dbContext.AdminUsers
                .FirstOrDefaultAsync(admin => admin.Id == userId, cancellationToken);
            if (user is not null)
            {
                user.IncrementTokenVersion();
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            _sessionValidator.Invalidate(userId);
        }

        return NoContent();
    }
}
