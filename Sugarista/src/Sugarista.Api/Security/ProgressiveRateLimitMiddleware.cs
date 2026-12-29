using System.Text.Json;
using Sugarista.Infrastructure.Data.DbConnection;

namespace Sugarista.Api.Security;

/// <summary>
/// Enforces cafe-tuned rate limits with progressive escalating cooldowns
/// (2m → 5m → 15m → 30m → 48h → Permanent Block).
/// Runs AFTER <c>UseAuthentication()</c> so authenticated admin requests are
/// partitioned per UserId instead of colliding on shared cafe Wi-Fi.
/// </summary>
public sealed class ProgressiveRateLimitMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ProgressiveRateLimitService _service;
    private readonly DbConnectionManager _dbConnectionManager;

    public ProgressiveRateLimitMiddleware(
        RequestDelegate next,
        ProgressiveRateLimitService service,
        DbConnectionManager dbConnectionManager)
    {
        _next = next;
        _service = service;
        _dbConnectionManager = dbConnectionManager;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!_dbConnectionManager.IsConfigured ||
            ProgressiveRateLimitService.IsExemptPath(context.Request.Path, context.User))
        {
            await _next(context);
            return;
        }

        var policy = ProgressiveRateLimitService.ResolvePolicy(context.Request.Path, context.Request.Method);
        var (clientKey, subjectLabel) = ProgressiveRateLimitService.ResolveClientIdentity(context);

        var decision = await _service.EvaluateAsync(
            clientKey,
            subjectLabel,
            policy,
            context.Request.Path.Value,
            DateTimeOffset.UtcNow,
            context.RequestAborted);

        if (decision.Allowed)
        {
            await _next(context);
            return;
        }

        context.Response.StatusCode = decision.IsPermanentBlock
            ? StatusCodes.Status403Forbidden
            : StatusCodes.Status429TooManyRequests;

        if (!decision.IsPermanentBlock && decision.RetryAfterSeconds > 0)
        {
            context.Response.Headers.RetryAfter = decision.RetryAfterSeconds.ToString();
        }

        context.Response.ContentType = "application/problem+json; charset=utf-8";
        var payload = new
        {
            title = decision.IsPermanentBlock ? "Permanent Rate-Limit Block" : "Too Many Requests",
            status = context.Response.StatusCode,
            detail = decision.Message,
            strike = decision.StrikeCount,
            permanent = decision.IsPermanentBlock,
            retryAfterSeconds = decision.RetryAfterSeconds,
            policy = decision.PolicyName,
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload), context.RequestAborted);
    }
}
