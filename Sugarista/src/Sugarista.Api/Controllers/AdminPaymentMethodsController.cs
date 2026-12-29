using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Full management of Payment Methods &amp; dedicated Sandbox Gateway inside Admin → Site Settings → روش‌های پرداخت.
/// </summary>
[Authorize]
[ApiController]
[Route("api/admin/payment-methods")]
public sealed class AdminPaymentMethodsController : ControllerBase
{
    public const string DefaultCallbackUrl = "https://sugarista.ir/api/payments/callback";
    public const int DefaultCallbackPort = 443;
    public const string DefaultServerIp = "193.176.242.144";

    private readonly IApplicationDbContext _dbContext;
    private readonly IPaymentGateway _paymentGateway;
    private readonly ISecretProtector _secretProtector;

    public AdminPaymentMethodsController(
        IApplicationDbContext dbContext,
        IPaymentGateway paymentGateway,
        ISecretProtector secretProtector)
    {
        _dbContext = dbContext;
        _paymentGateway = paymentGateway;
        _secretProtector = secretProtector;
    }

    [HttpGet]
    [RequirePermission(AdminPermissions.SiteSettings.View)]
    public async Task<IActionResult> List(CancellationToken ct = default)
    {
        await EnsureBuiltInSandboxExistsAsync(ct);

        var items = await _dbContext.PaymentGatewayConfigs
            .AsNoTracking()
            .OrderByDescending(g => g.IsSandbox)
            .ThenBy(g => g.DisplayOrder)
            .ThenBy(g => g.Title)
            .ToListAsync(ct);

        var scheme = Request.IsHttps ? "https" : Request.Scheme;
        var host = Request.Host.Value;
        var detectedCallbackUrl = !string.IsNullOrWhiteSpace(host) &&
                                  !host.Contains("localhost", StringComparison.OrdinalIgnoreCase) &&
                                  !host.StartsWith("127.", StringComparison.Ordinal)
            ? $"{scheme}://{host}/api/payments/callback"
            : DefaultCallbackUrl;

        return Ok(new
        {
            callbackInfo = new
            {
                callbackUrl = detectedCallbackUrl,
                productionCallbackUrl = DefaultCallbackUrl,
                callbackPort = DefaultCallbackPort,
                serverIp = DefaultServerIp,
                protocol = "HTTPS (GET / POST)",
            },
            items = items.Select(MapDto),
        });
    }

    [HttpPost]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> Create([FromBody] UpsertPaymentMethodDto request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return BadRequest(new { message = "عنوان روش پرداخت / درگاه الزامی است." });
        }

        var key = string.IsNullOrWhiteSpace(request.Key)
            ? $"{request.ProviderType.ToString().ToLowerInvariant()}-{Guid.NewGuid().ToString("N")[..6]}"
            : request.Key.Trim().ToLowerInvariant();

        if (await _dbContext.PaymentGatewayConfigs.AnyAsync(g => g.Key == key, ct))
        {
            return Conflict(new { message = "کلید این درگاه تکراری است." });
        }

        if (request.IsDefault)
        {
            await ClearOtherDefaultsAsync(null, ct);
        }

        var entity = PaymentGatewayConfig.Create(
            key: key,
            title: request.Title,
            providerType: request.ProviderType,
            isEnabled: request.IsEnabled,
            isDefault: request.IsDefault,
            isSandbox: request.IsSandbox,
            merchantId: request.MerchantId,
            terminalPassword: _secretProtector.Protect(request.TerminalPassword),
            callbackUrl: request.CallbackUrl,
            sandboxDefaultOutcome: request.SandboxDefaultOutcome,
            sandboxDelayMs: request.SandboxDelayMs,
            description: request.Description,
            displayOrder: request.DisplayOrder);

        _dbContext.PaymentGatewayConfigs.Add(entity);
        await _dbContext.SaveChangesAsync(ct);

        return Ok(MapDto(entity));
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpsertPaymentMethodDto request, CancellationToken ct = default)
    {
        var entity = await _dbContext.PaymentGatewayConfigs.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (entity is null) return NotFound(new { message = "روش پرداخت یافت نشد." });

        if (request.IsDefault)
        {
            await ClearOtherDefaultsAsync(id, ct);
        }

        entity.Update(
            title: request.Title,
            providerType: entity.Key == "sandbox" ? PaymentGatewayProviderType.Sandbox : request.ProviderType,
            isEnabled: request.IsEnabled,
            isDefault: request.IsDefault,
            isSandbox: entity.Key == "sandbox" || request.IsSandbox,
            merchantId: request.MerchantId,
            terminalPassword: _secretProtector.Protect(request.TerminalPassword),
            callbackUrl: request.CallbackUrl,
            sandboxDefaultOutcome: request.SandboxDefaultOutcome,
            sandboxDelayMs: request.SandboxDelayMs,
            description: request.Description,
            displayOrder: request.DisplayOrder);

        await _dbContext.SaveChangesAsync(ct);
        return Ok(MapDto(entity));
    }

    [HttpPost("{id:guid}/toggle")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> Toggle(Guid id, [FromBody] TogglePaymentMethodDto request, CancellationToken ct = default)
    {
        var entity = await _dbContext.PaymentGatewayConfigs.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (entity is null) return NotFound(new { message = "روش پرداخت یافت نشد." });

        entity.SetEnabled(request.IsEnabled);
        if (!request.IsEnabled && entity.IsDefault)
        {
            entity.SetDefault(false);
        }

        await _dbContext.SaveChangesAsync(ct);
        return Ok(MapDto(entity));
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct = default)
    {
        var entity = await _dbContext.PaymentGatewayConfigs.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (entity is null) return NotFound();

        if (string.Equals(entity.Key, "sandbox", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = "درگاه سندباکس اختصاصی قابل حذف نیست؛ می‌توانید آن را غیرفعال کنید." });
        }

        _dbContext.PaymentGatewayConfigs.Remove(entity);
        await _dbContext.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Runs an isolated end-to-end self-test of the Sandbox gateway (Request → Callback URL → Verify)
    /// without creating any fake order in the production database.
    /// </summary>
    [HttpPost("sandbox/test-transaction")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<IActionResult> RunSandboxSelfTest([FromBody] SandboxTestRequestDto? request, CancellationToken ct = default)
    {
        await EnsureBuiltInSandboxExistsAsync(ct);
        var sandbox = await _dbContext.PaymentGatewayConfigs
            .AsNoTracking()
            .FirstAsync(g => g.Key == "sandbox", ct);

        if (!sandbox.IsEnabled)
        {
            return BadRequest(new { message = "درگاه سندباکس غیرفعال است. ابتدا آن را فعال کنید و دوباره تست بگیرید." });
        }

        var testAmount = request?.Amount is > 0 ? request.Amount.Value : 10_000m;
        var testOrderId = Guid.NewGuid();
        var reqResult = await _paymentGateway.RequestPaymentAsync(
            testOrderId,
            testAmount,
            sandbox.CallbackUrl,
            "تست سلامت درگاه سندباکس شوگریستا",
            ct);

        if (sandbox.SandboxDelayMs > 0)
        {
            await Task.Delay(Math.Min(sandbox.SandboxDelayMs, 2000), ct);
        }

        var outcome = request?.ForceOutcome ?? sandbox.SandboxDefaultOutcome;
        if (outcome is SandboxPaymentOutcome.Failed or SandboxPaymentOutcome.Cancelled)
        {
            return Ok(new
            {
                success = false,
                status = outcome == SandboxPaymentOutcome.Cancelled ? "CANCELLED" : "FAILED",
                authority = reqResult.Authority,
                redirectUrl = reqResult.RedirectUrl,
                referenceId = (string?)null,
                amount = testAmount,
                callbackUrl = sandbox.CallbackUrl,
                message = outcome == SandboxPaymentOutcome.Cancelled
                    ? "شبیه‌سازی انصراف کاربر از پرداخت با موفقیت انجام شد."
                    : "شبیه‌سازی خطای بانکی با موفقیت انجام شد.",
            });
        }

        var verify = await _paymentGateway.VerifyPaymentAsync(reqResult.Authority, testAmount, ct);
        return Ok(new
        {
            success = verify.IsSuccessful,
            status = verify.IsSuccessful ? "VERIFIED" : "FAILED",
            authority = reqResult.Authority,
            redirectUrl = reqResult.RedirectUrl,
            referenceId = verify.ReferenceId,
            amount = testAmount,
            callbackUrl = sandbox.CallbackUrl,
            message = verify.IsSuccessful
                ? $"تراکنش تستی سندباکس با موفقیت تأیید شد (کد رهگیری: {verify.ReferenceId})."
                : verify.Message,
        });
    }

    private async Task EnsureBuiltInSandboxExistsAsync(CancellationToken ct)
    {
        if (await _dbContext.PaymentGatewayConfigs.AnyAsync(g => g.Key == "sandbox", ct))
        {
            return;
        }

        _dbContext.PaymentGatewayConfigs.Add(PaymentGatewayConfig.CreateBuiltInSandbox());
        await _dbContext.SaveChangesAsync(ct);
    }

    private async Task ClearOtherDefaultsAsync(Guid? exceptId, CancellationToken ct)
    {
        var currentDefaults = await _dbContext.PaymentGatewayConfigs
            .Where(g => g.IsDefault && (!exceptId.HasValue || g.Id != exceptId.Value))
            .ToListAsync(ct);

        foreach (var g in currentDefaults)
        {
            g.SetDefault(false);
        }
    }

    private static object MapDto(PaymentGatewayConfig g) => new
    {
        id = g.Id,
        key = g.Key,
        title = g.Title,
        providerType = g.ProviderType.ToString(),
        providerTypeValue = (int)g.ProviderType,
        isEnabled = g.IsEnabled,
        isDefault = g.IsDefault,
        isSandbox = g.IsSandbox,
        isBuiltIn = string.Equals(g.Key, "sandbox", StringComparison.OrdinalIgnoreCase),
        merchantId = g.MerchantId,
        hasTerminalPassword = !string.IsNullOrWhiteSpace(g.TerminalPassword),
        callbackUrl = g.CallbackUrl,
        sandboxDefaultOutcome = g.SandboxDefaultOutcome.ToString(),
        sandboxDefaultOutcomeValue = (int)g.SandboxDefaultOutcome,
        sandboxDelayMs = g.SandboxDelayMs,
        description = g.Description,
        displayOrder = g.DisplayOrder,
        updatedAt = g.LastModifiedAt ?? g.CreatedAt,
    };
}

public sealed record UpsertPaymentMethodDto(
    string? Key,
    string Title,
    PaymentGatewayProviderType ProviderType,
    bool IsEnabled,
    bool IsDefault,
    bool IsSandbox,
    string? MerchantId,
    string? TerminalPassword,
    string? CallbackUrl,
    SandboxPaymentOutcome SandboxDefaultOutcome = SandboxPaymentOutcome.AskUser,
    int SandboxDelayMs = 400,
    string? Description = null,
    int DisplayOrder = 0);

public sealed record TogglePaymentMethodDto(bool IsEnabled);

public sealed record SandboxTestRequestDto(
    decimal? Amount = null,
    SandboxPaymentOutcome? ForceOutcome = null);
