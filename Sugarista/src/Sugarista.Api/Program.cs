using Serilog;
using Serilog.Events;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Sugarista.Api.Controllers;
using Sugarista.Api.Middleware;
using Sugarista.Api.Authorization;
using Sugarista.Api.Auth;
using Sugarista.Api.Security;
using Sugarista.Application;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Infrastructure;
using Sugarista.Application.Common.Options;
using Sugarista.Infrastructure.Auth;
using Sugarista.Infrastructure.Data;
using Sugarista.Infrastructure.Data.DbConnection;
using Sugarista.Infrastructure.Logging;
using Sugarista.Infrastructure.Settings;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

builder.Services.AddApplication();
builder.Services.AddInfrastructure(configuration);
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<Sugarista.Application.Blog.IMagCacheService, Sugarista.Api.Mag.MagCacheService>();

builder.Services.AddScoped<Sugarista.Api.Filters.ActivityLogFilter>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    static string ClientKey(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    options.AddPolicy("checkout", context =>
        RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    options.AddPolicy("uploads", context =>
        RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 2;
    // Trust only loopback and RFC1918 private Docker/LAN reverse proxies, never arbitrary external sources.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Loopback, 8));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.IPv6Loopback, 128));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("10.0.0.0"), 8));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("172.16.0.0"), 12));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("192.168.0.0"), 16));
});

builder.Services.AddControllers(options =>
    {
        options.Filters.Add<Sugarista.Api.Filters.ActivityLogFilter>();
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        options.JsonSerializerOptions.Converters.Add(new Sugarista.Application.Common.Text.PersianNumberJsonConverterFactory());
    });
builder.Services.AddCors(options =>
{
    options.AddPolicy("AppCors", policy =>
    {
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
        else
        {
            policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    });
});

// ── JWT signing key resolution — self-configuration, never throws ────────────
// Priority: Jwt__SigningKey from config/env → app-setup.json → generate one and
// persist it. A production run NEVER fails because of a placeholder or missing
// signing key; and the key stays stable across restarts and rebuilds once it
// has been persisted. The store is stateless (every call re-reads the file), so
// a local instance here is safe; the same singleton is registered for DI below.
var appSetupStore = new AppSetupStore(
    new DbConfigStore(builder.Environment, configuration, NullLogger<DbConfigStore>.Instance),
    NullLogger<AppSetupStore>.Instance);

// ── Lightweight logging infrastructure (Serilog) ────────────────────────────
// Console (docker logs) + rolling compact-JSON files in a dedicated volume,
// bounded async queue (drop-on-full + counted), repeat collapsing, secret
// redaction, optional Seq, runtime-changeable level via the admin panel.
// Created before the host builds so every first log line already flows
// through it; flushed on shutdown. Details: Sugarista.Infrastructure/Logging.
var loggingInfrastructure = SerilogLoggingInfrastructure.Create(
    configuration, builder.Environment, appSetupStore);

builder.Logging.ClearProviders(); // no duplicate console output: Serilog owns logging
// Serilog.Extensions.Hosting ≥10 no longer assigns the static Log.Logger with
// the instance overload — but Serilog internals (e.g. UseSerilogRequestLogging)
// resolve through it. Assign explicitly so every path uses the same pipeline.
Log.Logger = loggingInfrastructure.Logger;
builder.Host.UseSerilog(loggingInfrastructure.Logger, dispose: false);
builder.Services.AddSingleton(loggingInfrastructure.Diagnostics);
builder.Services.AddSingleton<IAuditLog>(staticAudit => loggingInfrastructure.Audit);
builder.Services.AddSingleton<SystemLogFileStore>();

var setupSecrets = appSetupStore.Load();
var setupProvidedAdmin = setupSecrets.HasBootstrapAdmin;

var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? new JwtOptions();

var effectiveSigningKey =
    AppSetupStore.IsSigningKeyUsable(jwtOptions.SigningKey) ? jwtOptions.SigningKey
    : AppSetupStore.IsSigningKeyUsable(setupSecrets.JwtSigningKey) ? setupSecrets.JwtSigningKey
    : null;

var jwtKeyWasAutoGenerated = false;
if (effectiveSigningKey is null)
{
    jwtKeyWasAutoGenerated = true;
    effectiveSigningKey = AppSetupStore.GenerateSigningKey();
    appSetupStore.PatchJwtSigningKey(effectiveSigningKey);
}

// Keep the resolved key visible to the pipeline without mutating configuration.
jwtOptions.SigningKey = effectiveSigningKey;
jwtOptions.Issuer = string.IsNullOrWhiteSpace(jwtOptions.Issuer) ? "Sugarista" : jwtOptions.Issuer;
jwtOptions.Audience = string.IsNullOrWhiteSpace(jwtOptions.Audience) ? "SugaristaAdmin" : jwtOptions.Audience;
if (jwtOptions.ExpirationMinutes < JwtOptions.MinExpirationMinutes)
{
    jwtOptions.ExpirationMinutes = JwtOptions.DefaultExpirationMinutes;
}
else if (jwtOptions.ExpirationMinutes > JwtOptions.MaxExpirationMinutes)
{
    jwtOptions.ExpirationMinutes = JwtOptions.MaxExpirationMinutes;
}

// And inject the same resolved values into DI (JwtTokenGenerator consumes
// IOptions<JwtOptions>) so token issuing and validation always agree — even
// when the key came from app-setup.json or was generated at first run.
builder.Services.PostConfigure<JwtOptions>(bound =>
{
    bound.SigningKey = effectiveSigningKey;
    bound.Issuer = jwtOptions.Issuer;
    bound.Audience = jwtOptions.Audience;
    bound.ExpirationMinutes = jwtOptions.ExpirationMinutes;
});

builder.Services.AddSingleton(appSetupStore);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey!)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // Support both standard Authorization: Bearer header and HttpOnly admin cookie.
                var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
                if (string.IsNullOrWhiteSpace(authHeader) ||
                    authHeader.Equals("Bearer __cookie__", StringComparison.OrdinalIgnoreCase))
                {
                    if (context.Request.Cookies.TryGetValue(AuthController.AdminAuthCookieName, out var cookieToken) &&
                        !string.IsNullOrWhiteSpace(cookieToken))
                    {
                        context.Token = cookieToken;
                    }
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var userIdRaw = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!Guid.TryParse(userIdRaw, out var userId))
                {
                    context.Fail("Invalid admin user identifier claim.");
                    return;
                }

                var versionRaw = context.Principal?.FindFirst("ver")?.Value;
                int? tokenVersion = int.TryParse(versionRaw, out var parsedVersion) ? parsedVersion : null;

                var validator = context.HttpContext.RequestServices
                    .GetRequiredService<IAdminSessionValidationService>();

                var validation = await validator.ValidateSessionAsync(
                    userId,
                    tokenVersion,
                    context.HttpContext.RequestAborted);

                if (!validation.IsValid)
                {
                    context.Fail("Admin session has been revoked or deactivated.");
                    return;
                }

                if (context.Principal?.Identity is ClaimsIdentity identity)
                {
                    var existingSuperClaim = identity.FindFirst(Sugarista.Domain.Constants.AdminPermissions.SuperAdminClaimType);
                    if (existingSuperClaim is not null)
                    {
                        identity.RemoveClaim(existingSuperClaim);
                    }
                    identity.AddClaim(new Claim(
                        Sugarista.Domain.Constants.AdminPermissions.SuperAdminClaimType,
                        validation.IsSuperAdmin.ToString()));

                    foreach (var stalePerm in identity.FindAll(Sugarista.Domain.Constants.AdminPermissions.ClaimType).ToList())
                    {
                        identity.RemoveClaim(stalePerm);
                    }

                    if (!validation.IsSuperAdmin && validation.Permissions.Count > 0)
                    {
                        foreach (var permission in validation.Permissions)
                        {
                            identity.AddClaim(new Claim(
                                Sugarista.Domain.Constants.AdminPermissions.ClaimType,
                                permission));
                        }
                    }
                }
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddSingleton<ProgressiveRateLimitService>();
builder.Services.AddEndpointsApiExplorer();
// Schema IDs use the full type name: two DTOs may share a short name
// (e.g. AdminMenuItemOptionDto in different namespaces) and would otherwise
// collide, failing swagger.json generation entirely.
builder.Services.AddSwaggerGen(options =>
    options.CustomSchemaIds(type => type.FullName!.Replace("+", ".")));
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<Sugarista.Api.Monitoring.SystemTelemetryCollector>();
builder.Services.AddSingleton<Sugarista.Api.Services.LiveVisitorPresenceStore>();
builder.Services.AddSingleton<Sugarista.Api.Services.PrintAgentPackageBuilder>();

var app = builder.Build();

// Flush the logging pipeline on normal shutdown (buffered events reach the
// files; audit closes cleanly).
app.Lifetime.ApplicationStopped.Register(loggingInfrastructure.Shutdown);

if (jwtKeyWasAutoGenerated)
{
    app.Logger.LogInformation(
        "No usable Jwt__SigningKey was configured — a strong random key was generated and saved to {Path}. It will stay the same across restarts and rebuilds.",
        appSetupStore.FilePath);
}

var dbConnectionManager = app.Services.GetRequiredService<DbConnectionManager>();

app.UseForwardedHeaders();
app.UseMiddleware<Sugarista.Api.Middleware.TelemetryAndSecurityMiddleware>();
app.UseExceptionHandling();

// Structured request logging WITHOUT request/response bodies (never logged
// by design). Noise paths (/health, static /api/files) log at Debug so they
// disappear from the default Information level; slow (≥1s) or failed
// requests are elevated.
app.UseSerilogRequestLogging(options =>
{
    options.MessageTemplate =
        "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0} ms";
    options.GetLevel = (httpContext, elapsed, exception) =>
    {
        if (exception is not null)
        {
            return LogEventLevel.Error;
        }

        if (httpContext.Response.StatusCode >= 500 || elapsed >= 1_000)
        {
            return LogEventLevel.Warning;
        }

        var path = httpContext.Request.Path;
        var isNoise =
            path.StartsWithSegments("/health") ||
            path.StartsWithSegments("/api/files");
        return isNoise ? LogEventLevel.Debug : LogEventLevel.Information;
    };
});

app.UseMiddleware<PrintAgentKeyMiddleware>();
app.UseMiddleware<PricingSyncKeyMiddleware>();

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    var isMagRoute = context.Request.Path.StartsWithSegments("/mag");
    var isSepRedirectRoute = context.Request.Path.StartsWithSegments("/api/payments/sep/redirect");
    headers.TryAdd("X-Content-Type-Options", "nosniff");
    headers.TryAdd("X-Frame-Options", "SAMEORIGIN");
    // SEP (Saman Electronic Payment) strictly requires a Referer header from the merchant origin.
    headers.TryAdd("Referrer-Policy", (isMagRoute || isSepRedirectRoute) ? "origin-when-cross-origin" : "no-referrer");
    headers.TryAdd("Permissions-Policy", "camera=(), microphone=(), geolocation=(), payment=()");
    headers.TryAdd("Cross-Origin-Resource-Policy", "same-site");

    // The first-run setup page, SEP handoff page, and public SSR magazine (/mag) need
    // scoped inline styles/scripts; JSON API endpoints keep the strictest CSP.
    if (isMagRoute)
    {
        headers.TryAdd("Content-Security-Policy",
            "default-src 'self'; style-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline'; img-src 'self' data: https:; font-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'");
    }
    else if (isSepRedirectRoute)
    {
        headers.TryAdd("Content-Security-Policy",
            "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; form-action https://sep.shaparak.ir https://*.sep.ir https:; frame-ancestors 'none'; base-uri 'none'");
    }
    else if (context.Request.Path.StartsWithSegments("/api/setup"))
    {
        headers.TryAdd("Content-Security-Policy",
            "default-src 'self'; style-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'");
    }
    else
    {
        headers.TryAdd("Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'; base-uri 'none'");
    }

    if (context.Request.IsHttps)
    {
        headers.TryAdd("Strict-Transport-Security", "max-age=31536000; includeSubDomains");
    }

    if (context.Request.Path.StartsWithSegments("/api") &&
        !context.Request.Path.StartsWithSegments("/api/files"))
    {
        headers.TryAdd("Cache-Control", "no-store");
    }

    await next();
});

// WordPress-style first-run gate: while the database is unconfigured, every
// request is blocked except /api/setup (page + endpoints) and /health.
app.UseMiddleware<SetupGateMiddleware>();

// Special-route control (admin panel): /api/setup and public /health can be
// opened/closed at runtime; flags persist in app-setup.json.
app.UseMiddleware<RouteControlMiddleware>();

if (dbConnectionManager.IsConfigured)
{
    var seeded = false;

    try
    {
        using (var scope = app.Services.CreateScope())
        {
            await scope.ServiceProvider
                .GetRequiredService<ApplicationDbContextSeeder>()
                .SeedAsync();
        }

        LogAdminBootstrapWarning(app, app.Logger, setupProvidedAdmin);
        seeded = true;
    }
    catch (Exception exception)
    {
        // Database exists in config but is unreachable right now (e.g. postgres
        // is still starting). Never crash the app: the site keeps answering and
        // migrations/seeding retry in the background.
        app.Logger.LogError(
            exception,
            "Initial database migration/seed failed — the database will be retried in the background.");
    }

    if (!seeded)
    {
        _ = RunBackgroundSeederAsync(app, setupProvidedAdmin, appSetupStore);
    }
}
else
{
    app.Logger.LogWarning(
        "Database is not configured yet. Starting in SETUP MODE: only /api/setup and /health respond. " +
        "Complete the first-run setup at /api/setup, or edit {ConfigPath}.",
        dbConnectionManager.ConfigFilePath);

    _ = RunBackgroundSeederAsync(app, setupProvidedAdmin, appSetupStore);
}

// Swagger is registered in every environment; in production it stays behind
// RouteControlMiddleware (default closed, openable from the admin panel).
// In Development it is always open.
app.UseSwagger();
app.UseSwaggerUI();

if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseCors("AppCors");
app.UseRateLimiter();

var fileStorageOptions = app.Configuration.GetSection(FileStorageOptions.SectionName).Get<FileStorageOptions>()
    ?? new FileStorageOptions();
var uploadsRoot = Path.IsPathRooted(fileStorageOptions.UploadRootPath)
    ? fileStorageOptions.UploadRootPath
    : Path.Combine(app.Environment.ContentRootPath, fileStorageOptions.UploadRootPath);
Directory.CreateDirectory(Path.Combine(uploadsRoot, "asset-photos"));
Directory.CreateDirectory(Path.Combine(uploadsRoot, "images"));

// Never expose private exports publicly under /api/files.
// Legacy /api/files/inventory-documents/* requests skip static files and fall through
// to the authenticated AdminUploadsController.GetInventoryDocument endpoint.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/files/exports", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    await next();
});

app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api/files/inventory-documents", StringComparison.OrdinalIgnoreCase),
    staticBranch =>
    {
        staticBranch.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(uploadsRoot),
            RequestPath = "/api/files",
            OnPrepareResponse = static context =>
            {
                // Image filenames are generated GUIDs and are never rewritten in place,
                // so the served content is immutable — cache aggressively.
                if (context.Context.Request.Path.Value?.Contains("/images/", StringComparison.OrdinalIgnoreCase) == true
                    || context.Context.Request.Path.Value?.Contains("/asset-photos/", StringComparison.OrdinalIgnoreCase) == true)
                {
                    context.Context.Response.Headers.CacheControl =
                        $"public, max-age={TimeSpan.FromDays(365).TotalSeconds:0}, immutable";
                }
            },
        });
    });

app.UseMiddleware<DigitNormalizationMiddleware>();
app.UseAuthentication();
app.UseMiddleware<ProgressiveRateLimitMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

// ── Background database migration/seed ──────────────────────────────────────
// Waits until the database is configured (setup mode) and/or reachable, then
// runs the same migration + seed that a normal start would have done.
static async Task RunBackgroundSeederAsync(WebApplication app, bool setupProvidedAdmin, AppSetupStore appSetupStore)
{
    var manager = app.Services.GetRequiredService<DbConnectionManager>();
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("DbSetup");

    try
    {
        var configured = await manager.WaitUntilConfiguredAsync(app.Lifetime.ApplicationStopping);
        if (!configured)
        {
            return; // shutdown while unconfigured
        }

        logger.LogInformation("Database configured — running migrations and seeding in the background.");

        // Making the app live must not wait for the seeder: requests are handled
        // in parallel while these retries run. Give DB startup a moment.
        await Task.Delay(TimeSpan.FromSeconds(5), app.Lifetime.ApplicationStopping);

        while (!app.Lifetime.ApplicationStopping.IsCancellationRequested)
        {
            try
            {
                using var scope = app.Services.CreateScope();
                await scope.ServiceProvider
                    .GetRequiredService<ApplicationDbContextSeeder>()
                    .SeedAsync(app.Lifetime.ApplicationStopping);

                logger.LogInformation("Database migrations and seeding completed automatically.");

                // Re-read the setup secrets: if the admin was chosen on /api/setup
                // after this process started, the file now says so — no warning.
                var providedAdmin = setupProvidedAdmin || appSetupStore.Load().HasBootstrapAdmin;
                LogAdminBootstrapWarning(app, logger, providedAdmin);

                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(
                    exception,
                    "Database is not reachable yet — retrying migration/seed in 5 seconds.");

                await Task.Delay(TimeSpan.FromSeconds(5), app.Lifetime.ApplicationStopping);
            }
        }
    }
    catch (OperationCanceledException)
    {
    }
    catch (Exception exception)
    {
        logger.LogError(
            exception,
            "Background database migration/seed failed. Restart the app to retry.");
    }
}

static void LogAdminBootstrapWarning(WebApplication app, object? logger = null, bool setupProvidedAdmin = false)
{
    Microsoft.Extensions.Logging.ILogger target = logger is Microsoft.Extensions.Logging.ILogger concrete
        ? concrete
        : app.Logger;

    if (!app.Environment.IsProduction() || setupProvidedAdmin)
    {
        return;
    }

    var adminOptions = app.Configuration
        .GetSection(AdminBootstrapOptions.SectionName)
        .Get<AdminBootstrapOptions>();

    if (adminOptions is not null &&
        string.Equals(adminOptions.Password, "ChangeMe123!", StringComparison.Ordinal))
    {
        target.LogCritical(
            "The bootstrap admin password is still the public default. Change it from the admin panel or set AdminBootstrap__Password before exposing this installation.");
    }
}
