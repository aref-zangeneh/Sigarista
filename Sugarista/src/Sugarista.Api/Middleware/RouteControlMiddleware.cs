using Microsoft.AspNetCore.Hosting;
using Sugarista.Infrastructure.Data.DbConnection;
using Sugarista.Infrastructure.Settings;

namespace Sugarista.Api.Middleware;

/// <summary>
/// Lets the admin open/close special public paths at runtime from the admin
/// panel. Currently controllable:
///   • /api/setup (+ /setup.html) — closed by default once the database is
///     configured; re-openable from the admin panel for e.g. password rotation.
///   • /health — open by default; closing it only affects requests that came
///     through the reverse proxy (X-Forwarded-For), never the container's
///     own healthcheck, so a "closed" health endpoint can not mark the
///     container unhealthy or take the stack down.
/// Flags live in app-setup.json and survive rebuilds/restarts.
/// </summary>
public sealed class RouteControlMiddleware
{
    private const string ForwardedForHeader = "X-Forwarded-For";
    private const string PublicMarkerHeader = "X-Sugarista-Public";

    private readonly RequestDelegate _next;
    private readonly DbConnectionManager _connectionManager;
    private readonly AppSetupStore _appSetupStore;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<RouteControlMiddleware> _logger;

    public RouteControlMiddleware(
        RequestDelegate next,
        DbConnectionManager connectionManager,
        AppSetupStore appSetupStore,
        IWebHostEnvironment environment,
        ILogger<RouteControlMiddleware> logger)
    {
        _next = next;
        _connectionManager = connectionManager;
        _appSetupStore = appSetupStore;
        _environment = environment;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (IsBlocked(context))
        {
            _logger.LogWarning(
                "Blocked request to {Path} from {RemoteIp} — the route is disabled in the admin panel.",
                context.Request.Path,
                context.Connection.RemoteIpAddress);

            // Closed special routes redirect to the public homepage instead of
            // answering 404, so a stale link lands somewhere useful.
            context.Response.Redirect("/", permanent: false);
            return;
        }

        await _next(context);
    }

    private bool IsBlocked(HttpContext context)
    {
        if (!_connectionManager.IsConfigured)
        {
            // First-run mode: the setup gate owns everything; the setup page
            // must stay reachable so a never-configured install can not be
            // locked out of its own configuration endpoint.
            return false;
        }

        var path = context.Request.Path;
        var secrets = _appSetupStore.Load();
        _appSetupStore.EnforceDbAdminExpiration();

        // /api/setup + /setup.html — default CLOSED once configured; auto-closes after TTL.
        if (IsSetupPath(path) && !_appSetupStore.IsSetupPageEffectiveOpen(secrets))
        {
            return true;
        }

        // /health — default OPEN, controlled from the admin panel. The nginx
        // proxy marks requests that came from outside with X-Sugarista-Public,
        // while the container's own healthcheck calls /health without it — so
        // closing /health never marks the container unhealthy.
        if (IsHealthPath(path) && !(secrets.PublicHealthEnabled ?? true))
        {
            return context.Request.Headers.ContainsKey(PublicMarkerHeader) ||
                   context.Request.Headers.ContainsKey(ForwardedForHeader);
        }

        // /swagger — default CLOSED in production (attack surface), always
        // open in Development. Auto-closes after TTL once opened in production.
        if (IsSwaggerPath(path) && !_appSetupStore.IsSwaggerEffectiveOpen(_environment.IsDevelopment(), secrets))
        {
            return true;
        }

        return false;
    }

    private static bool IsSetupPath(PathString path)
    {
        if (path.StartsWithSegments("/api/setup"))
        {
            return true;
        }

        return path.Value is not null &&
               (path.Value.Equals("/setup.html", StringComparison.OrdinalIgnoreCase) ||
                path.Value.StartsWith("/setup.html?", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsHealthPath(PathString path) =>
        path.Value is not null &&
        (path.Value.Equals("/health", StringComparison.OrdinalIgnoreCase) ||
         path.Value.StartsWith("/health/", StringComparison.OrdinalIgnoreCase));

    private static bool IsSwaggerPath(PathString path) =>
        path.StartsWithSegments("/swagger");
}
