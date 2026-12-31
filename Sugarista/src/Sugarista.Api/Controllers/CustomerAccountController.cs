using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Auth.Queries.GetCustomerAuthState;
using Sugarista.Application.Locations;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Strictly cookie-authenticated customer self-service endpoints for managing
/// profile information and multiple saved Shipping &amp; Billing addresses.
/// </summary>
[AllowAnonymous]
[EnableRateLimiting("checkout")]
[Route("api/customers/me")]
public sealed class CustomerAccountController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly INeshanMapService _neshanMapService;

    public CustomerAccountController(
        IApplicationDbContext dbContext,
        INeshanMapService neshanMapService)
    {
        _dbContext = dbContext;
        _neshanMapService = neshanMapService;
    }

    private async Task<CustomerAuthStateDto?> ResolveAuthAsync(CancellationToken cancellationToken)
    {
        var token = Request.Cookies[CustomerAuthController.SessionCookieName];
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        return await Mediator.Send(new GetCustomerAuthStateQuery(token), cancellationToken);
    }

    [HttpGet("profile")]
    public async Task<ActionResult<CustomerAccountProfileDto>> GetProfile(CancellationToken cancellationToken)
    {
        var auth = await ResolveAuthAsync(cancellationToken);
        if (auth is null)
        {
            return Unauthorized(new { message = "برای مشاهده پروفایل، ابتدا با شماره موبایل خود وارد شوید." });
        }

        var customer = await _dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == auth.CustomerId, cancellationToken);

        if (customer is null)
        {
            return NotFound(new { message = "حساب کاربری یافت نشد." });
        }

        var addressesCount = await _dbContext.CustomerAddresses
            .AsNoTracking()
            .CountAsync(a => a.CustomerId == customer.Id && a.IsActive, cancellationToken);

        var birthdayEditable = await _dbContext.SiteSettings
            .AsNoTracking()
            .Select(s => s.BirthdayEditableByCustomer)
            .FirstOrDefaultAsync(cancellationToken);

        return Ok(new CustomerAccountProfileDto(
            CustomerId: customer.Id,
            PersianName: customer.PersianName,
            PhoneNumber: customer.PhoneNumber,
            Email: customer.Email,
            DateOfBirth: customer.DateOfBirth?.ToString("yyyy-MM-dd"),
            LoyaltyPoints: customer.LoyaltyPoints,
            AddressesCount: addressesCount,
            BirthdayEditable: birthdayEditable || !customer.DateOfBirth.HasValue));
    }

    [HttpPut("profile")]
    public async Task<ActionResult<CustomerAccountProfileDto>> UpdateProfile(
        [FromBody] UpdateCustomerAccountProfileRequest request,
        CancellationToken cancellationToken)
    {
        var auth = await ResolveAuthAsync(cancellationToken);
        if (auth is null)
        {
            return Unauthorized(new { message = "برای ویرایش پروفایل، ابتدا با شماره موبایل خود وارد شوید." });
        }

        var customer = await _dbContext.Customers
            .FirstOrDefaultAsync(c => c.Id == auth.CustomerId, cancellationToken);

        if (customer is null)
        {
            return NotFound(new { message = "حساب کاربری یافت نشد." });
        }

        var name = (request.PersianName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            return BadRequest(new { message = "نام و نام خانوادگی معتبر الزامی است." });
        }

        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (email is not null && (email.Length > 200 || !email.Contains('@')))
        {
            return BadRequest(new { message = "فرمت ایمیل واردشده معتبر نیست." });
        }

        try
        {
            customer.Update(name, email, customer.Notes, customer.IsActive);

            if (!string.IsNullOrWhiteSpace(request.DateOfBirth))
            {
                if (!DateOnly.TryParse(request.DateOfBirth.Trim(), out var parsedDob))
                {
                    return BadRequest(new { message = "فرمت تاریخ تولد نامعتبر است." });
                }

                var settings = await _dbContext.SiteSettings
                    .AsNoTracking()
                    .Select(s => new { s.BirthdayEditableByCustomer })
                    .FirstOrDefaultAsync(cancellationToken);

                if (customer.DateOfBirth.HasValue &&
                    customer.DateOfBirth.Value != parsedDob &&
                    settings is { BirthdayEditableByCustomer: false })
                {
                    return BadRequest(new { message = "تغییر تاریخ تولد پس از ثبت اولیه غیرفعال است." });
                }

                customer.SetDateOfBirth(parsedDob);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }

        return await GetProfile(cancellationToken);
    }

    [HttpGet("addresses")]
    public async Task<ActionResult<IReadOnlyList<CustomerAddressDto>>> GetAddresses(CancellationToken cancellationToken)
    {
        var auth = await ResolveAuthAsync(cancellationToken);
        if (auth is null)
        {
            return Unauthorized(new { message = "برای مشاهده آدرس‌ها، ابتدا با شماره موبایل خود وارد شوید." });
        }

        var cafeCoords = await _dbContext.SiteSettings
            .AsNoTracking()
            .Select(s => new { s.CafeLatitude, s.CafeLongitude })
            .FirstOrDefaultAsync(cancellationToken);

        var rows = await _dbContext.CustomerAddresses
            .AsNoTracking()
            .Where(a => a.CustomerId == auth.CustomerId && a.IsActive)
            .OrderByDescending(a => a.IsDefaultShipping)
            .ThenByDescending(a => a.IsDefaultBilling)
            .ThenByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken);

        return Ok(rows.Select(a => ToDto(a, cafeCoords?.CafeLatitude, cafeCoords?.CafeLongitude)).ToList());
    }

    [HttpPost("addresses")]
    public async Task<ActionResult<CustomerAddressDto>> CreateAddress(
        [FromBody] UpsertCustomerAddressRequest request,
        CancellationToken cancellationToken)
    {
        var auth = await ResolveAuthAsync(cancellationToken);
        if (auth is null)
        {
            return Unauthorized(new { message = "برای ثبت آدرس، ابتدا با شماره موبایل خود وارد شوید." });
        }

        var activeCount = await _dbContext.CustomerAddresses
            .CountAsync(a => a.CustomerId == auth.CustomerId && a.IsActive, cancellationToken);
        if (activeCount >= 20)
        {
            return BadRequest(new { message = "حداکثر ۲۰ آدرس ذخیره شده مجاز است. لطفاً یکی از آدرس‌های قبلی را حذف کنید." });
        }

        var kind = ParseKind(request.AddressKind);
        var (enrichedZone, enrichedNeighborhood, inTraffic, inOddEven) =
            await EnrichFromNeshanIfMissingAsync(request, cancellationToken);

        var setDefaultShipping = request.IsDefaultShipping || (activeCount == 0 && kind is CustomerAddressKind.Both or CustomerAddressKind.Shipping);
        var setDefaultBilling = request.IsDefaultBilling || (activeCount == 0 && kind is CustomerAddressKind.Both or CustomerAddressKind.Billing);

        try
        {
            if (setDefaultShipping || setDefaultBilling)
            {
                await ClearDefaultsAsync(auth.CustomerId, setDefaultShipping, setDefaultBilling, exceptId: null, cancellationToken);
            }

            var entity = new CustomerAddress(
                customerId: auth.CustomerId,
                title: request.Title ?? string.Empty,
                addressKind: kind,
                recipientName: string.IsNullOrWhiteSpace(request.RecipientName) ? auth.PersianName : request.RecipientName,
                recipientPhone: string.IsNullOrWhiteSpace(request.RecipientPhone) ? auth.PhoneNumber : request.RecipientPhone,
                formattedAddress: request.FormattedAddress ?? string.Empty,
                latitude: request.Latitude,
                longitude: request.Longitude,
                province: request.Province,
                city: request.City,
                tehranZone: enrichedZone,
                neighborhood: enrichedNeighborhood,
                plaque: request.Plaque,
                unit: request.Unit,
                postalCode: request.PostalCode,
                notes: request.Notes,
                inTrafficZone: inTraffic,
                inOddEvenZone: inOddEven,
                isDefaultShipping: setDefaultShipping,
                isDefaultBilling: setDefaultBilling);

            _dbContext.CustomerAddresses.Add(entity);
            await _dbContext.SaveChangesAsync(cancellationToken);

            var cafeCoords = await _dbContext.SiteSettings
                .AsNoTracking()
                .Select(s => new { s.CafeLatitude, s.CafeLongitude })
                .FirstOrDefaultAsync(cancellationToken);

            return Ok(ToDto(entity, cafeCoords?.CafeLatitude, cafeCoords?.CafeLongitude));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("addresses/{id:guid}")]
    public async Task<ActionResult<CustomerAddressDto>> UpdateAddress(
        Guid id,
        [FromBody] UpsertCustomerAddressRequest request,
        CancellationToken cancellationToken)
    {
        var auth = await ResolveAuthAsync(cancellationToken);
        if (auth is null)
        {
            return Unauthorized(new { message = "برای ویرایش آدرس، ابتدا وارد شوید." });
        }

        var entity = await _dbContext.CustomerAddresses
            .FirstOrDefaultAsync(a => a.Id == id && a.CustomerId == auth.CustomerId && a.IsActive, cancellationToken);

        if (entity is null)
        {
            return NotFound(new { message = "آدرس موردنظر یافت نشد." });
        }

        var kind = ParseKind(request.AddressKind);
        var (enrichedZone, enrichedNeighborhood, inTraffic, inOddEven) =
            await EnrichFromNeshanIfMissingAsync(request, cancellationToken);

        try
        {
            entity.Update(
                title: request.Title ?? string.Empty,
                addressKind: kind,
                recipientName: string.IsNullOrWhiteSpace(request.RecipientName) ? auth.PersianName : request.RecipientName,
                recipientPhone: string.IsNullOrWhiteSpace(request.RecipientPhone) ? auth.PhoneNumber : request.RecipientPhone,
                formattedAddress: request.FormattedAddress ?? string.Empty,
                latitude: request.Latitude,
                longitude: request.Longitude,
                province: request.Province,
                city: request.City,
                tehranZone: enrichedZone,
                neighborhood: enrichedNeighborhood,
                plaque: request.Plaque,
                unit: request.Unit,
                postalCode: request.PostalCode,
                notes: request.Notes,
                inTrafficZone: inTraffic,
                inOddEvenZone: inOddEven);

            if (request.IsDefaultShipping)
            {
                await ClearDefaultsAsync(auth.CustomerId, shipping: true, billing: false, exceptId: entity.Id, cancellationToken);
                entity.SetDefaultShipping(true);
            }

            if (request.IsDefaultBilling)
            {
                await ClearDefaultsAsync(auth.CustomerId, shipping: false, billing: true, exceptId: entity.Id, cancellationToken);
                entity.SetDefaultBilling(true);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            var cafeCoords = await _dbContext.SiteSettings
                .AsNoTracking()
                .Select(s => new { s.CafeLatitude, s.CafeLongitude })
                .FirstOrDefaultAsync(cancellationToken);

            return Ok(ToDto(entity, cafeCoords?.CafeLatitude, cafeCoords?.CafeLongitude));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("addresses/{id:guid}")]
    public async Task<IActionResult> DeleteAddress(Guid id, CancellationToken cancellationToken)
    {
        var auth = await ResolveAuthAsync(cancellationToken);
        if (auth is null)
        {
            return Unauthorized(new { message = "ابتدا وارد حساب کاربری خود شوید." });
        }

        var entity = await _dbContext.CustomerAddresses
            .FirstOrDefaultAsync(a => a.Id == id && a.CustomerId == auth.CustomerId && a.IsActive, cancellationToken);

        if (entity is null)
        {
            return NotFound(new { message = "آدرس موردنظر یافت نشد." });
        }

        var wasDefaultShip = entity.IsDefaultShipping;
        var wasDefaultBill = entity.IsDefaultBilling;
        entity.Deactivate();

        if (wasDefaultShip || wasDefaultBill)
        {
            var fallback = await _dbContext.CustomerAddresses
                .Where(a => a.CustomerId == auth.CustomerId && a.IsActive && a.Id != entity.Id)
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (fallback is not null)
            {
                if (wasDefaultShip) fallback.SetDefaultShipping(true);
                if (wasDefaultBill) fallback.SetDefaultBilling(true);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("addresses/{id:guid}/set-default")]
    public async Task<IActionResult> SetDefaultAddress(
        Guid id,
        [FromBody] SetDefaultAddressRequest request,
        CancellationToken cancellationToken)
    {
        var auth = await ResolveAuthAsync(cancellationToken);
        if (auth is null)
        {
            return Unauthorized(new { message = "ابتدا وارد حساب کاربری خود شوید." });
        }

        var entity = await _dbContext.CustomerAddresses
            .FirstOrDefaultAsync(a => a.Id == id && a.CustomerId == auth.CustomerId && a.IsActive, cancellationToken);

        if (entity is null)
        {
            return NotFound(new { message = "آدرس موردنظر یافت نشد." });
        }

        var target = (request?.Target ?? "shipping").Trim().ToLowerInvariant();
        var setShip = target is "shipping" or "both";
        var setBill = target is "billing" or "both";

        await ClearDefaultsAsync(auth.CustomerId, setShip, setBill, exceptId: entity.Id, cancellationToken);
        if (setShip) entity.SetDefaultShipping(true);
        if (setBill) entity.SetDefaultBilling(true);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private async Task ClearDefaultsAsync(
        Guid customerId,
        bool shipping,
        bool billing,
        Guid? exceptId,
        CancellationToken cancellationToken)
    {
        var existing = await _dbContext.CustomerAddresses
            .Where(a => a.CustomerId == customerId && a.IsActive && (exceptId == null || a.Id != exceptId.Value))
            .ToListAsync(cancellationToken);

        foreach (var item in existing)
        {
            if (shipping && item.IsDefaultShipping) item.SetDefaultShipping(false);
            if (billing && item.IsDefaultBilling) item.SetDefaultBilling(false);
        }
    }

    private async Task<(int? TehranZone, string? Neighborhood, bool? InTraffic, bool? InOddEven)>
        EnrichFromNeshanIfMissingAsync(UpsertCustomerAddressRequest request, CancellationToken cancellationToken)
    {
        var zone = request.TehranZone;
        var neighborhood = request.Neighborhood;
        var inTraffic = request.InTrafficZone;
        var inOddEven = request.InOddEvenZone;

        if (request.Latitude.HasValue && request.Longitude.HasValue && (!zone.HasValue || string.IsNullOrWhiteSpace(neighborhood)))
        {
            var rev = await _neshanMapService.ReverseGeocodeAsync(request.Latitude.Value, request.Longitude.Value, cancellationToken);
            if (rev.Success)
            {
                zone ??= rev.TehranZone;
                if (string.IsNullOrWhiteSpace(neighborhood)) neighborhood = rev.Neighbourhood;
                inTraffic ??= rev.InTrafficZone;
                inOddEven ??= rev.InOddEvenZone;
            }
        }

        return (zone, neighborhood, inTraffic, inOddEven);
    }

    private static CustomerAddressKind ParseKind(string? raw)
    {
        if (Enum.TryParse<CustomerAddressKind>(raw, ignoreCase: true, out var parsed))
        {
            return parsed;
        }

        return CustomerAddressKind.Both;
    }

    private static CustomerAddressDto ToDto(CustomerAddress a, double? cafeLat, double? cafeLng)
    {
        decimal? straightLineKm = null;
        if (cafeLat.HasValue && cafeLng.HasValue && a.Latitude.HasValue && a.Longitude.HasValue)
        {
            straightLineKm = Math.Round((decimal)GeoMath.HaversineKm(cafeLat.Value, cafeLng.Value, a.Latitude.Value, a.Longitude.Value), 2);
        }

        return new CustomerAddressDto(
            Id: a.Id,
            Title: a.Title,
            AddressKind: a.AddressKind.ToString(),
            RecipientName: a.RecipientName,
            RecipientPhone: a.RecipientPhone,
            Province: a.Province,
            City: a.City,
            TehranZone: a.TehranZone,
            Neighborhood: a.Neighborhood,
            FormattedAddress: a.FormattedAddress,
            Plaque: a.Plaque,
            Unit: a.Unit,
            PostalCode: a.PostalCode,
            Notes: a.Notes,
            Latitude: a.Latitude,
            Longitude: a.Longitude,
            InTrafficZone: a.InTrafficZone,
            InOddEvenZone: a.InOddEvenZone,
            IsDefaultShipping: a.IsDefaultShipping,
            IsDefaultBilling: a.IsDefaultBilling,
            StraightLineDistanceKm: straightLineKm);
    }

    public sealed record CustomerAccountProfileDto(
        Guid CustomerId,
        string PersianName,
        string PhoneNumber,
        string? Email,
        string? DateOfBirth,
        decimal LoyaltyPoints,
        int AddressesCount,
        bool BirthdayEditable);

    public sealed record UpdateCustomerAccountProfileRequest(
        string? PersianName,
        string? Email,
        string? DateOfBirth);

    public sealed record CustomerAddressDto(
        Guid Id,
        string Title,
        string AddressKind,
        string RecipientName,
        string RecipientPhone,
        string Province,
        string City,
        int? TehranZone,
        string? Neighborhood,
        string FormattedAddress,
        string? Plaque,
        string? Unit,
        string? PostalCode,
        string? Notes,
        double? Latitude,
        double? Longitude,
        bool? InTrafficZone,
        bool? InOddEvenZone,
        bool IsDefaultShipping,
        bool IsDefaultBilling,
        decimal? StraightLineDistanceKm);

    public sealed record UpsertCustomerAddressRequest(
        string? Title,
        string? AddressKind,
        string? RecipientName,
        string? RecipientPhone,
        string? Province,
        string? City,
        int? TehranZone,
        string? Neighborhood,
        string? FormattedAddress,
        string? Plaque,
        string? Unit,
        string? PostalCode,
        string? Notes,
        double? Latitude,
        double? Longitude,
        bool? InTrafficZone = null,
        bool? InOddEvenZone = null,
        bool IsDefaultShipping = false,
        bool IsDefaultBilling = false);

    public sealed record SetDefaultAddressRequest(string? Target);
}
