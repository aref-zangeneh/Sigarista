using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Auth;
using Sugarista.Api.Authorization;
using Sugarista.Api.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Admin endpoints for inspecting thermal PrintAgent status and downloading a
/// ready-to-run macOS ZIP bundle pre-configured with the server URL, active
/// PrintAgent API key, printer name, Vazirmatn fonts, and double-click .command scripts.
/// </summary>
[ApiController]
[Authorize]
[Route("api/admin/print-agent")]
public sealed class AdminPrintAgentController : ControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IPrintAgentStatusTracker _statusTracker;
    private readonly PrintAgentPackageBuilder _packageBuilder;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AdminPrintAgentController> _logger;

    public AdminPrintAgentController(
        IApplicationDbContext dbContext,
        IPrintAgentStatusTracker statusTracker,
        PrintAgentPackageBuilder packageBuilder,
        IConfiguration configuration,
        ILogger<AdminPrintAgentController> logger)
    {
        _dbContext = dbContext;
        _statusTracker = statusTracker;
        _packageBuilder = packageBuilder;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpGet("info")]
    [RequirePermission(AdminPermissions.SiteSettings.View)]
    public async Task<ActionResult<PrintAgentBundleInfoResponse>> GetInfo(CancellationToken cancellationToken)
    {
        var snapshot = _statusTracker.GetSnapshot();
        var pendingCount = await _dbContext.PrintJobs
            .AsNoTracking()
            .CountAsync(j => j.Status == PrintJobStatus.Pending || j.Status == PrintJobStatus.Dispatched, cancellationToken);
        var failedCount = await _dbContext.PrintJobs
            .AsNoTracking()
            .CountAsync(j => j.Status == PrintJobStatus.Failed, cancellationToken);

        var apiKey = _configuration.GetSection(PrintAgentOptions.SectionName)[nameof(PrintAgentOptions.ApiKey)];

        return Ok(new PrintAgentBundleInfoResponse(
            AgentOnline: snapshot.IsOnline,
            LastSeenAt: snapshot.LastSeenAt,
            ActivePrinterName: snapshot.PrinterName,
            PendingCount: pendingCount,
            FailedCount: failedCount,
            DefaultServerUrl: ResolveDefaultServerUrl(),
            DefaultPrinterName: string.IsNullOrWhiteSpace(snapshot.PrinterName) ? "GA-E200I" : snapshot.PrinterName,
            DefaultPollSeconds: 1,
            ApiKeyConfigured: !string.IsNullOrWhiteSpace(apiKey),
            BundleAvailable: _packageBuilder.IsBundleAvailable()));
    }

    [HttpPost("download-bundle")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public IActionResult DownloadBundle([FromBody] DownloadPrintAgentBundleRequest? body)
    {
        var apiKey = _configuration.GetSection(PrintAgentOptions.SectionName)[nameof(PrintAgentOptions.ApiKey)];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return BadRequest(new
            {
                message = "کلید اتصال ایجنت چاپگر (PRINT_AGENT_KEY) روی سرور تنظیم نشده است.",
            });
        }

        if (!_packageBuilder.IsBundleAvailable())
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                message = "فایل‌های بستهٔ ایجنت چاپگر روی سرور یافت نشدند.",
            });
        }

        var serverUrl = string.IsNullOrWhiteSpace(body?.ServerUrl)
            ? ResolveDefaultServerUrl()
            : body.ServerUrl.Trim();
        var printerName = string.IsNullOrWhiteSpace(body?.PrinterName)
            ? "GA-E200I"
            : body.PrinterName.Trim();
        var pollSeconds = body?.PollSeconds ?? 1;

        try
        {
            var zipBytes = _packageBuilder.BuildMacOsZip(new PrintAgentBundleRequest(
                ServerUrl: serverUrl,
                ApiKey: apiKey,
                PrinterName: printerName,
                PollSeconds: pollSeconds));

            _logger.LogInformation(
                "Admin {User} downloaded ready-to-run macOS PrintAgent ZIP bundle (printer={Printer}, server={Server}).",
                User?.Identity?.Name ?? "unknown",
                printerName,
                serverUrl);

            Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
            Response.Headers.Pragma = "no-cache";
            return File(zipBytes, "application/zip", "Sugarista-PrintAgent-macOS.zip");
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private string ResolveDefaultServerUrl()
    {
        var configuredOrigin = _configuration["App:PublicOrigin"]?.Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(configuredOrigin) &&
            Uri.TryCreate(configuredOrigin, UriKind.Absolute, out _))
        {
            return configuredOrigin;
        }

        var scheme = Request.Headers["X-Forwarded-Proto"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(scheme))
        {
            scheme = Request.Scheme;
        }

        var host = Request.Host.HasValue ? Request.Host.Value : "localhost";
        return $"{scheme}://{host}".TrimEnd('/');
    }

    public sealed record PrintAgentBundleInfoResponse(
        bool AgentOnline,
        DateTimeOffset? LastSeenAt,
        string? ActivePrinterName,
        int PendingCount,
        int FailedCount,
        string DefaultServerUrl,
        string DefaultPrinterName,
        int DefaultPollSeconds,
        bool ApiKeyConfigured,
        bool BundleAvailable);

    public sealed record DownloadPrintAgentBundleRequest(
        string? PrinterName,
        string? ServerUrl,
        int? PollSeconds);
}
