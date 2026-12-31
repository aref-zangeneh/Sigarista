using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Auth.Queries.GetCustomerAuthState;
using Sugarista.Application.Locations;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Public location intelligence, Neshan map proxy (protects the server-side service API key),
/// Tehran 22-district catalog, and live checkout delivery-eligibility evaluation.
/// </summary>
[AllowAnonymous]
[EnableRateLimiting("checkout")]
[Route("api/locations")]
public sealed class LocationsController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly INeshanMapService _neshanMapService;

    public LocationsController(
        IApplicationDbContext dbContext,
        INeshanMapService neshanMapService)
    {
        _dbContext = dbContext;
        _neshanMapService = neshanMapService;
    }

    [HttpGet("public-config")]
    public async Task<ActionResult<PublicLocationConfigDto>> GetPublicConfig(CancellationToken cancellationToken)
    {
        var s = await _dbContext.SiteSettings
            .AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.CafeName,
                x.Address,
                x.CafeLatitude,
                x.CafeLongitude,
                x.NeshanWebMapKey,
                HasServiceKey = !string.IsNullOrWhiteSpace(x.NeshanServiceApiKey),
                x.ShowMapRoutingInFooter,
                x.DeliveryDistanceCalculationMode,
                x.DeliveryVehicleType,
                x.DefaultDeliveryRadiusKm,
                x.DeliveryRestrictionModel,
            })
            .FirstOrDefaultAsync(cancellationToken);

        var hasCoords = s?.CafeLatitude is not null && s.CafeLongitude is not null;

        return Ok(new PublicLocationConfigDto(
            CafeName: s?.CafeName ?? "کافه شوگریستا",
            CafeAddress: s?.Address ?? string.Empty,
            CafeLatitude: s?.CafeLatitude,
            CafeLongitude: s?.CafeLongitude,
            NeshanWebMapKey: s?.NeshanWebMapKey ?? string.Empty,
            HasNeshanServiceKey: s?.HasServiceKey ?? false,
            ShowMapRoutingInFooter: s?.ShowMapRoutingInFooter ?? true,
            NeshanNavigationUrl: hasCoords ? GeoMath.BuildNeshanNavigationUrl(s!.CafeLatitude!.Value, s.CafeLongitude!.Value) : null,
            NeshanShareUrl: hasCoords ? GeoMath.BuildNeshanShareUrl(s!.CafeLatitude!.Value, s.CafeLongitude!.Value) : null,
            GoogleMapsNavigationUrl: hasCoords ? GeoMath.BuildGoogleMapsNavigationUrl(s!.CafeLatitude!.Value, s.CafeLongitude!.Value) : null,
            DefaultDeliveryRadiusKm: s?.DefaultDeliveryRadiusKm ?? 4.0m,
            DeliveryDistanceCalculationMode: s?.DeliveryDistanceCalculationMode ?? "NeshanWithFallback",
            DeliveryVehicleType: s?.DeliveryVehicleType ?? "motorcycle",
            DeliveryRestrictionModel: s?.DeliveryRestrictionModel ?? "Hybrid",
            TehranDistricts: GeoMath.TehranDistricts));
    }

    [HttpGet("search")]
    public async Task<ActionResult<IReadOnlyList<NeshanSearchItemDto>>> Search(
        [FromQuery] string term,
        [FromQuery] double? lat = null,
        [FromQuery] double? lng = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(term) || term.Trim().Length < 2)
        {
            return Ok(Array.Empty<NeshanSearchItemDto>());
        }

        var items = await _neshanMapService.SearchAsync(term, lat, lng, cancellationToken);
        return Ok(items);
    }

    [HttpGet("reverse")]
    public async Task<ActionResult<NeshanReverseGeocodeDto>> Reverse(
        [FromQuery] double lat,
        [FromQuery] double lng,
        CancellationToken cancellationToken = default)
    {
        var result = await _neshanMapService.ReverseGeocodeAsync(lat, lng, cancellationToken);
        return Ok(result);
    }

    [HttpPost("evaluate-delivery")]
    public async Task<ActionResult<EvaluateDeliveryResponseDto>> EvaluateDelivery(
        [FromBody] EvaluateDeliveryRequestDto request,
        CancellationToken cancellationToken = default)
    {
        Guid? authCustomerId = null;
        if (Request.Cookies.TryGetValue(CustomerAuthController.SessionCookieName, out var token) &&
            !string.IsNullOrWhiteSpace(token))
        {
            var auth = await Mediator.Send(new GetCustomerAuthStateQuery(token), cancellationToken);
            authCustomerId = auth?.CustomerId;
        }

        var settings = await _dbContext.SiteSettings
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .Select(s => new
            {
                s.CafeLatitude,
                s.CafeLongitude,
                s.DefaultDeliveryRadiusKm,
                s.DeliveryDistanceCalculationMode,
                s.DeliveryVehicleType,
            })
            .FirstOrDefaultAsync(cancellationToken);

        var hasCafeCoords = settings?.CafeLatitude is not null && settings.CafeLongitude is not null;
        var globalRadius = settings?.DefaultDeliveryRadiusKm ?? 4.0m;

        // Resolve cart items cleanly from authoritative DB menu items & categories
        var requestedItems = request.Items ?? [];
        var menuItemIds = requestedItems.Select(i => i.MenuItemId).Distinct().ToList();
        var menuMap = menuItemIds.Count == 0
            ? new Dictionary<Guid, (string PersianName, Guid CategoryId, string CategoryName, decimal Price)>()
            : await _dbContext.MenuItems
                .AsNoTracking()
                .Include(m => m.Category)
                .Where(m => menuItemIds.Contains(m.Id))
                .ToDictionaryAsync(
                    m => m.Id,
                    m => (
                        PersianName: m.PersianName,
                        CategoryId: m.CategoryId,
                        CategoryName: m.Category != null ? m.Category.Name : "دسته‌بندی",
                        Price: m.SpecialOfferPrice ?? m.Price),
                    cancellationToken);

        var cartInputs = new List<DeliveryCartItemInput>();
        foreach (var line in requestedItems)
        {
            if (line.Quantity <= 0 || !menuMap.TryGetValue(line.MenuItemId, out var meta))
            {
                continue;
            }

            var unitPrice = line.UnitPrice is > 0 ? line.UnitPrice.Value : meta.Price;
            cartInputs.Add(new DeliveryCartItemInput(
                line.MenuItemId,
                meta.CategoryId,
                meta.PersianName,
                meta.CategoryName,
                line.Quantity,
                unitPrice * line.Quantity));
        }

        var cartSubtotal = request.CartSubtotal is > 0
            ? request.CartSubtotal.Value
            : cartInputs.Sum(i => i.LineTotal);

        // Resolve shipping destination (from saved address owned by signed-in customer, or inline coords)
        DeliveryDestinationInput? destination = null;
        if (request.AddressId.HasValue && authCustomerId.HasValue)
        {
            var saved = await _dbContext.CustomerAddresses
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    a => a.Id == request.AddressId.Value && a.CustomerId == authCustomerId.Value && a.IsActive,
                    cancellationToken);

            if (saved is not null)
            {
                destination = new DeliveryDestinationInput(
                    saved.Latitude,
                    saved.Longitude,
                    saved.TehranZone,
                    saved.Neighborhood,
                    saved.FormattedAddress);
            }
        }
        else if (request.Latitude.HasValue && request.Longitude.HasValue)
        {
            destination = new DeliveryDestinationInput(
                request.Latitude,
                request.Longitude,
                request.TehranZone,
                request.Neighborhood,
                request.FormattedAddress);
        }

        var methods = await _dbContext.DeliveryMethods
            .AsNoTracking()
            .Where(m => m.IsActive && m.IsAvailableOnline)
            .OrderBy(m => m.DisplayOrder)
            .ThenBy(m => m.PersianName)
            .ToListAsync(cancellationToken);

        // Calculate distance per vehicle profile (cached inside NeshanMapService so at most 1-2 API calls)
        var distanceCache = new Dictionary<string, DistanceMeasurement>(StringComparer.OrdinalIgnoreCase);
        DistanceMeasurement? primaryDistance = null;

        if (hasCafeCoords && destination?.Latitude is double dLat && destination.Longitude is double dLng)
        {
            var defaultVehicle = settings?.DeliveryVehicleType ?? "motorcycle";
            primaryDistance = await _neshanMapService.CalculateDistanceAsync(
                settings!.CafeLatitude!.Value,
                settings.CafeLongitude!.Value,
                dLat,
                dLng,
                vehicleTypeOverride: defaultVehicle,
                cancellationToken: cancellationToken);
            distanceCache[defaultVehicle] = primaryDistance;
        }

        var evaluatedList = new List<EvaluatedDeliveryMethodDto>(methods.Count);
        foreach (var method in methods)
        {
            DistanceMeasurement? methodDistance = primaryDistance;
            if (method.RequiresAddress && hasCafeCoords && destination?.Latitude is double mLat && destination.Longitude is double mLng)
            {
                var rules = DeliveryMethodRules.Parse(method.RulesJson, method.FulfillmentType);
                var vehicle = rules.VehicleType ?? (settings?.DeliveryVehicleType ?? "motorcycle");
                if (!distanceCache.TryGetValue(vehicle, out methodDistance))
                {
                    methodDistance = await _neshanMapService.CalculateDistanceAsync(
                        settings!.CafeLatitude!.Value,
                        settings.CafeLongitude!.Value,
                        mLat,
                        mLng,
                        vehicleTypeOverride: vehicle,
                        cancellationToken: cancellationToken);
                    distanceCache[vehicle] = methodDistance;
                }
            }

            evaluatedList.Add(DeliveryEligibilityEngine.Evaluate(
                method,
                cartInputs,
                cartSubtotal,
                destination,
                methodDistance,
                hasCafeCoords,
                globalRadius,
                isCustomerAuthenticated: authCustomerId.HasValue));
        }

        Guid? recommendedId = null;
        if (destination is not null)
        {
            recommendedId = evaluatedList.FirstOrDefault(m => m.IsEligible && m.RequiresAddress)?.DeliveryMethodId
                ?? evaluatedList.FirstOrDefault(m => m.IsEligible)?.DeliveryMethodId;
        }
        else
        {
            recommendedId = evaluatedList.FirstOrDefault(m => m.IsEligible && !m.RequiresAddress)?.DeliveryMethodId
                ?? evaluatedList.FirstOrDefault(m => m.IsEligible)?.DeliveryMethodId;
        }

        return Ok(new EvaluateDeliveryResponseDto(
            IsAuthenticated: authCustomerId.HasValue,
            HasCafeCoordinates: hasCafeCoords,
            CafeLatitude: settings?.CafeLatitude,
            CafeLongitude: settings?.CafeLongitude,
            DistanceKm: primaryDistance?.DistanceKm,
            DurationMinutes: primaryDistance?.DurationMinutes,
            DistanceSource: primaryDistance?.Source,
            RecommendedMethodId: recommendedId,
            Methods: evaluatedList));
    }

    public sealed record PublicLocationConfigDto(
        string CafeName,
        string CafeAddress,
        double? CafeLatitude,
        double? CafeLongitude,
        string NeshanWebMapKey,
        bool HasNeshanServiceKey,
        bool ShowMapRoutingInFooter,
        string? NeshanNavigationUrl,
        string? NeshanShareUrl,
        string? GoogleMapsNavigationUrl,
        decimal DefaultDeliveryRadiusKm,
        string DeliveryDistanceCalculationMode,
        string DeliveryVehicleType,
        string DeliveryRestrictionModel,
        IReadOnlyList<TehranDistrictInfo> TehranDistricts);

    public sealed record EvaluateDeliveryItemDto(
        Guid MenuItemId,
        int Quantity,
        decimal? UnitPrice = null);

    public sealed record EvaluateDeliveryRequestDto(
        IReadOnlyList<EvaluateDeliveryItemDto>? Items,
        decimal? CartSubtotal = null,
        Guid? AddressId = null,
        double? Latitude = null,
        double? Longitude = null,
        int? TehranZone = null,
        string? Neighborhood = null,
        string? FormattedAddress = null);

    public sealed record EvaluateDeliveryResponseDto(
        bool IsAuthenticated,
        bool HasCafeCoordinates,
        double? CafeLatitude,
        double? CafeLongitude,
        decimal? DistanceKm,
        int? DurationMinutes,
        string? DistanceSource,
        Guid? RecommendedMethodId,
        IReadOnlyList<EvaluatedDeliveryMethodDto> Methods);
}
