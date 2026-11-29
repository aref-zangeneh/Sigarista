using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.ContentPlanning;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

[ApiController]
public sealed class SupplierProposalsController : ControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly IDateTime _dateTime;
    private readonly IAuditLog _auditLog;

    public SupplierProposalsController(
        IApplicationDbContext db,
        IDateTime dateTime,
        IAuditLog auditLog)
    {
        _db = db;
        _dateTime = dateTime;
        _auditLog = auditLog;
    }

    // ── Public Endpoint: Prospective Supplier Pitch Form ─────────────────────
    [AllowAnonymous]
    [HttpPost("api/public/supplier-proposals")]
    public async Task<IActionResult> SubmitPublicProposal(
        [FromBody] PublicSubmitSupplierProposalRequest req,
        CancellationToken ct)
    {
        // Honeypot spam trap
        if (!string.IsNullOrWhiteSpace(req.WebsiteTrap))
        {
            return Ok(new { trackingCode = "SUP-00000", message = "درخواست شما ثبت شد." });
        }

        if (string.IsNullOrWhiteSpace(req.CompanyOrBrandName))
            return BadRequest(new { message = "نام برند یا شرکت الزامی است." });
        if (string.IsNullOrWhiteSpace(req.ContactName))
            return BadRequest(new { message = "نام و نام خانوادگی رابط الزامی است." });

        var normalizedPhone = NormalizeDigits(req.PhoneNumber);
        if (string.IsNullOrWhiteSpace(normalizedPhone) || normalizedPhone.Length < 8)
            return BadRequest(new { message = "شماره تماس معتبر وارد کنید." });

        if (string.IsNullOrWhiteSpace(req.ProductTitle))
            return BadRequest(new { message = "عنوان محصول یا محصولات پیشنهادی الزامی است." });
        if (string.IsNullOrWhiteSpace(req.ProductPresentation) || req.ProductPresentation.Trim().Length < 10)
            return BadRequest(new { message = "لطفاً توضیحات کوتاهی درباره محصول، کیفیت و شرایط همکاری بنویسید." });

        var trackingCode = await GenerateTrackingCodeAsync(ct);

        var proposal = new SupplierProposal
        {
            TrackingCode = trackingCode,
            CompanyOrBrandName = req.CompanyOrBrandName.Trim()[..Math.Min(req.CompanyOrBrandName.Trim().Length, 200)],
            ContactName = req.ContactName.Trim()[..Math.Min(req.ContactName.Trim().Length, 160)],
            PhoneNumber = normalizedPhone[..Math.Min(normalizedPhone.Length, 40)],
            SecondaryPhone = TrimMax(NormalizeDigits(req.SecondaryPhone), 40),
            Email = TrimMax(req.Email, 180),
            City = TrimMax(req.City, 100),
            WebsiteOrInstagram = TrimMax(req.WebsiteOrInstagram, 300),
            ProductCategory = string.IsNullOrWhiteSpace(req.ProductCategory) ? "سایر" : TrimMax(req.ProductCategory, 120)!,
            ProductTitle = req.ProductTitle.Trim()[..Math.Min(req.ProductTitle.Trim().Length, 240)],
            ProductPresentation = req.ProductPresentation.Trim()[..Math.Min(req.ProductPresentation.Trim().Length, 4000)],
            PriceRangeOrUnitPrice = TrimMax(req.PriceRangeOrUnitPrice, 300),
            MinimumOrderQuantity = TrimMax(req.MinimumOrderQuantity, 200),
            DeliveryTerms = TrimMax(req.DeliveryTerms, 500),
            SampleAvailable = req.SampleAvailable,
            CatalogOrSampleLink = TrimMax(req.CatalogOrSampleLink, 600),
            Status = SupplierProposalStatus.New
        };

        _db.SupplierProposals.Add(proposal);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            trackingCode = proposal.TrackingCode,
            message = "پیشنهاد همکاری و معرفی محصول شما با موفقیت ثبت شد. تیم خرید شوگاریستا پس از بررسی با شما تماس می‌گیرد."
        });
    }

    // ── Admin Endpoints: Manage Prospective Suppliers Bank ───────────────────
    [Authorize]
    [RequirePermission(AdminPermissions.Suppliers.View)]
    [HttpGet("api/admin/supplier-proposals")]
    public async Task<IActionResult> GetAdminProposals(
        [FromQuery] SupplierProposalStatus? status,
        [FromQuery] string? category,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 40,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 150);

        var tz = ContentPlanningHelpers.ResolveTimeZone("Asia/Tehran");
        var query = _db.SupplierProposals.AsNoTracking().AsQueryable();

        if (status.HasValue) query = query.Where(p => p.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(p => p.ProductCategory == category.Trim());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLowerInvariant();
            query = query.Where(p =>
                p.CompanyOrBrandName.ToLower().Contains(q) ||
                p.ContactName.ToLower().Contains(q) ||
                p.PhoneNumber.Contains(q) ||
                p.ProductTitle.ToLower().Contains(q) ||
                p.TrackingCode.ToLower().Contains(q));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var counts = await _db.SupplierProposals.AsNoTracking()
            .GroupBy(p => p.Status)
            .Select(g => new { Status = g.Key.ToString(), Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, ct);

        return Ok(new
        {
            total,
            page,
            pageSize,
            counts,
            items = rows.Select(p => new
            {
                p.Id,
                p.TrackingCode,
                p.CompanyOrBrandName,
                p.ContactName,
                p.PhoneNumber,
                p.SecondaryPhone,
                p.Email,
                p.City,
                p.WebsiteOrInstagram,
                p.ProductCategory,
                p.ProductTitle,
                p.ProductPresentation,
                p.PriceRangeOrUnitPrice,
                p.MinimumOrderQuantity,
                p.DeliveryTerms,
                p.SampleAvailable,
                p.CatalogOrSampleLink,
                Status = p.Status.ToString(),
                p.Rating,
                p.AdminNotes,
                p.ConvertedSupplierId,
                p.ConvertedAtUtc,
                p.CreatedAt,
                JalaliDate = ContentPlanningHelpers.FormatJalaliDate(p.CreatedAt, tz)
            })
        });
    }

    [Authorize]
    [RequirePermission(AdminPermissions.Suppliers.Update)]
    [HttpPut("api/admin/supplier-proposals/{id:guid}")]
    public async Task<IActionResult> UpdateProposal(
        Guid id,
        [FromBody] AdminUpdateSupplierProposalRequest req,
        CancellationToken ct)
    {
        var proposal = await _db.SupplierProposals.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proposal is null) return NotFound();

        proposal.Status = req.Status;
        proposal.Rating = req.Rating.HasValue ? Math.Clamp(req.Rating.Value, 1, 5) : null;
        proposal.AdminNotes = TrimMax(req.AdminNotes, 2000);

        await _db.SaveChangesAsync(ct);
        return Ok(new { proposal.Id, Status = proposal.Status.ToString(), proposal.Rating, proposal.AdminNotes });
    }

    [Authorize]
    [RequirePermission(AdminPermissions.Suppliers.Create)]
    [HttpPost("api/admin/supplier-proposals/{id:guid}/convert")]
    public async Task<IActionResult> ConvertToActiveSupplier(Guid id, CancellationToken ct)
    {
        var proposal = await _db.SupplierProposals.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proposal is null) return NotFound();

        if (proposal.ConvertedSupplierId.HasValue)
        {
            return Conflict(new { message = "این پیشنهاد قبلاً به تأمین‌کننده فعال تبدیل شده است." });
        }

        var phones = new List<string> { proposal.PhoneNumber };
        if (!string.IsNullOrWhiteSpace(proposal.SecondaryPhone))
        {
            phones.Add(proposal.SecondaryPhone);
        }

        var notesParts = new List<string>
        {
            $"محصول پیشنهادی: {proposal.ProductTitle} ({proposal.ProductCategory})"
        };
        if (!string.IsNullOrWhiteSpace(proposal.PriceRangeOrUnitPrice))
            notesParts.Add($"حدود قیمت: {proposal.PriceRangeOrUnitPrice}");
        if (!string.IsNullOrWhiteSpace(proposal.City))
            notesParts.Add($"شهر: {proposal.City}");
        if (!string.IsNullOrWhiteSpace(proposal.AdminNotes))
            notesParts.Add($"یادداشت: {proposal.AdminNotes}");

        var maxOrder = await _db.Suppliers.AsNoTracking().MaxAsync(s => (int?)s.DisplayOrder, ct) ?? 0;

        var supplier = new Supplier(
            persianName: proposal.CompanyOrBrandName,
            phoneNumber: proposal.PhoneNumber,
            contactName: proposal.ContactName,
            notes: string.Join(" | ", notesParts),
            displayOrder: maxOrder + 1,
            isActive: true,
            phoneNumbers: phones);

        _db.Suppliers.Add(supplier);
        proposal.Status = SupplierProposalStatus.Converted;
        proposal.ConvertedSupplierId = supplier.Id;
        proposal.ConvertedAtUtc = _dateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        _auditLog.Write("supplier.proposal.converted", proposal.CompanyOrBrandName, new { proposal.Id, supplierId = supplier.Id });

        return Ok(new
        {
            supplierId = supplier.Id,
            message = $"«{supplier.PersianName}» با موفقیت به فهرست تأمین‌کنندگان فعال اضافه شد."
        });
    }

    [Authorize]
    [RequirePermission(AdminPermissions.Suppliers.Delete)]
    [HttpDelete("api/admin/supplier-proposals/{id:guid}")]
    public async Task<IActionResult> DeleteProposal(Guid id, CancellationToken ct)
    {
        var proposal = await _db.SupplierProposals.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proposal is null) return NotFound();
        _db.SupplierProposals.Remove(proposal);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<string> GenerateTrackingCodeAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var code = $"SUP-{Random.Shared.Next(10000, 99999)}";
            if (!await _db.SupplierProposals.AsNoTracking().AnyAsync(p => p.TrackingCode == code, ct))
            {
                return code;
            }
        }
        return $"SUP-{Guid.NewGuid():N}"[..11].ToUpperInvariant();
    }

    private static string? TrimMax(string? raw, int max)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var t = raw.Trim();
        return t.Length <= max ? t : t[..max];
    }

    private static string NormalizeDigits(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var chars = raw.Trim().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '۰' and <= '۹') chars[i] = (char)('0' + (chars[i] - '۰'));
            else if (chars[i] is >= '٠' and <= '٩') chars[i] = (char)('0' + (chars[i] - '٠'));
        }
        return new string(chars);
    }
}

public sealed record PublicSubmitSupplierProposalRequest(
    string CompanyOrBrandName,
    string ContactName,
    string PhoneNumber,
    string? SecondaryPhone,
    string? Email,
    string? City,
    string? WebsiteOrInstagram,
    string? ProductCategory,
    string ProductTitle,
    string ProductPresentation,
    string? PriceRangeOrUnitPrice,
    string? MinimumOrderQuantity,
    string? DeliveryTerms,
    bool SampleAvailable,
    string? CatalogOrSampleLink,
    string? WebsiteTrap = null);

public sealed record AdminUpdateSupplierProposalRequest(
    SupplierProposalStatus Status,
    int? Rating,
    string? AdminNotes);
