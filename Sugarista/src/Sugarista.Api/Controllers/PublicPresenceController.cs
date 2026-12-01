using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sugarista.Api.Services;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Zero-DB anonymous visitor presence beacon endpoint.
/// Receives lightweight throttled heartbeats from storefront visitors and updates
/// the O(1) in-memory <see cref="LiveVisitorPresenceStore"/>.
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/public/presence")]
public class PublicPresenceController : ControllerBase
{
    private readonly LiveVisitorPresenceStore _store;

    public PublicPresenceController(LiveVisitorPresenceStore store)
    {
        _store = store;
    }

    [HttpPost("heartbeat")]
    public IActionResult Heartbeat([FromBody] VisitorHeartbeatInput input)
    {
        if (input is null || string.IsNullOrWhiteSpace(input.VisitorId))
        {
            return NoContent();
        }

        var forwardedFor = Request.Headers["X-Forwarded-For"].FirstOrDefault();
        var ip = !string.IsNullOrWhiteSpace(forwardedFor)
            ? forwardedFor.Split(',')[0].Trim()
            : HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.FirstOrDefault();

        _store.RecordHeartbeat(input, ip, userAgent);
        return NoContent();
    }

    [HttpPost("leave")]
    public IActionResult Leave([FromBody] VisitorLeaveInput input)
    {
        _store.RemoveVisitor(input?.VisitorId);
        return NoContent();
    }
}

public record VisitorLeaveInput(string? VisitorId);
