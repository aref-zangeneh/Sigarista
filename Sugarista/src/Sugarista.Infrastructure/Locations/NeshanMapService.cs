using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Locations;

namespace Sugarista.Infrastructure.Locations;

/// <summary>
/// Server-side client for Neshan Maps Platform Web Services (api.neshan.org):
/// - v5/reverse (address, neighborhood, Tehran municipality_zone 1..22, traffic/odd-even zones)
/// - v1/search (Persian address/POI autocomplete)
/// - v1/distance-matrix (road distance &amp; duration for motorcycle/car with automatic Haversine fallback)
/// Keeps the secret service API key strictly on the server and caches responses in memory to protect quota.
/// </summary>
public sealed class NeshanMapService : INeshanMapService
{
    private const double DefaultTehranLat = 35.7219;
    private const double DefaultTehranLng = 51.3347;

    private readonly HttpClient _httpClient;
    private readonly IApplicationDbContext _dbContext;
    private readonly IMemoryCache _cache;
    private readonly ILogger<NeshanMapService> _logger;

    public NeshanMapService(
        HttpClient httpClient,
        IApplicationDbContext dbContext,
        IMemoryCache cache,
        ILogger<NeshanMapService> logger)
    {
        _httpClient = httpClient;
        _dbContext = dbContext;
        _cache = cache;
        _logger = logger;
    }

    public async Task<NeshanReverseGeocodeDto> ReverseGeocodeAsync(
        double lat,
        double lng,
        CancellationToken cancellationToken = default)
    {
        if (lat is < -90 or > 90 || lng is < -180 or > 180)
        {
            return new NeshanReverseGeocodeDto(false, null, null, null, null, null, null, null, null, "Invalid", "مختصات جغرافیایی نامعتبر است.");
        }

        var settings = await GetLocationConfigAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(settings.ServiceApiKey))
        {
            return new NeshanReverseGeocodeDto(
                Success: false,
                FormattedAddress: null,
                Neighbourhood: null,
                City: "تهران",
                State: "تهران",
                RouteName: null,
                TehranZone: null,
                InTrafficZone: null,
                InOddEvenZone: null,
                Source: "Unconfigured",
                ErrorMessage: "کلید وب‌سرویس نشان در تنظیمات سایت ثبت نشده است؛ می‌توانید آدرس و منطقه تهران را دستی وارد کنید.");
        }

        var cacheKey = $"neshan:rev:{lat.ToString("F4", CultureInfo.InvariantCulture)}:{lng.ToString("F4", CultureInfo.InvariantCulture)}";
        if (_cache.TryGetValue<NeshanReverseGeocodeDto>(cacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"https://api.neshan.org/v5/reverse?lat={lat:0.######}&lng={lng:0.######}");

            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Api-Key", settings.ServiceApiKey);

            using var res = await _httpClient.SendAsync(req, cancellationToken);
            var body = await res.Content.ReadAsStringAsync(cancellationToken);

            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("Neshan reverse geocode failed ({Status}): {Body}", (int)res.StatusCode, Truncate(body));
                return new NeshanReverseGeocodeDto(false, null, null, null, null, null, null, null, null, "Error",
                    $"خطا در دریافت آدرس از نشان (کد {(int)res.StatusCode}).");
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            var formatted = TryGetString(root, "formatted_address");
            var neighbourhood = TryGetString(root, "neighbourhood");
            var city = TryGetString(root, "city");
            var state = TryGetString(root, "state");
            var routeName = TryGetString(root, "route_name");
            var zoneRaw = TryGetString(root, "municipality_zone");
            var tehranZone = GeoMath.ParseTehranZone(zoneRaw);
            var inTraffic = TryGetBool(root, "in_traffic_zone");
            var inOddEven = TryGetBool(root, "in_odd_even_zone");

            var dto = new NeshanReverseGeocodeDto(
                Success: true,
                FormattedAddress: formatted,
                Neighbourhood: neighbourhood,
                City: string.IsNullOrWhiteSpace(city) ? "تهران" : city,
                State: string.IsNullOrWhiteSpace(state) ? "تهران" : state,
                RouteName: routeName,
                TehranZone: tehranZone,
                InTrafficZone: inTraffic,
                InOddEvenZone: inOddEven,
                Source: "Neshan");

            _cache.Set(cacheKey, dto, TimeSpan.FromHours(24));
            return dto;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Neshan reverse geocode exception for ({Lat},{Lng})", lat, lng);
            return new NeshanReverseGeocodeDto(false, null, null, null, null, null, null, null, null, "Error",
                "ارتباط با سرویس آدرس‌یابی نشان موقتاً برقرار نشد؛ لطفاً آدرس را دستی تکمیل کنید.");
        }
    }

    public async Task<IReadOnlyList<NeshanSearchItemDto>> SearchAsync(
        string term,
        double? centerLat = null,
        double? centerLng = null,
        CancellationToken cancellationToken = default)
    {
        var cleaned = (term ?? string.Empty).Trim();
        if (cleaned.Length < 2)
        {
            return [];
        }

        var settings = await GetLocationConfigAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(settings.ServiceApiKey))
        {
            return [];
        }

        var lat = centerLat ?? settings.CafeLatitude ?? DefaultTehranLat;
        var lng = centerLng ?? settings.CafeLongitude ?? DefaultTehranLng;

        var cacheKey = $"neshan:search:{GeoMath.NormalizePersianText(cleaned)}:{lat.ToString("F2", CultureInfo.InvariantCulture)}:{lng.ToString("F2", CultureInfo.InvariantCulture)}";
        if (_cache.TryGetValue<IReadOnlyList<NeshanSearchItemDto>>(cacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"https://api.neshan.org/v1/search?term={Uri.EscapeDataString(cleaned)}&lat={lat:0.######}&lng={lng:0.######}");

            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Api-Key", settings.ServiceApiKey);

            using var res = await _httpClient.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("Neshan search failed with HTTP {Status}", (int)res.StatusCode);
                return [];
            }

            var body = await res.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("items", out var itemsEl) || itemsEl.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var results = new List<NeshanSearchItemDto>();
            foreach (var item in itemsEl.EnumerateArray())
            {
                if (!item.TryGetProperty("location", out var locEl)) continue;
                var y = TryGetDouble(locEl, "y"); // Neshan search uses y = lat, x = lng
                var x = TryGetDouble(locEl, "x");
                if (!y.HasValue || !x.HasValue) continue;

                results.Add(new NeshanSearchItemDto(
                    Title: TryGetString(item, "title") ?? string.Empty,
                    Address: TryGetString(item, "address") ?? string.Empty,
                    Neighbourhood: TryGetString(item, "neighbourhood"),
                    Region: TryGetString(item, "region"),
                    Category: TryGetString(item, "category"),
                    Lat: y.Value,
                    Lng: x.Value));

                if (results.Count >= 10) break;
            }

            _cache.Set<IReadOnlyList<NeshanSearchItemDto>>(cacheKey, results, TimeSpan.FromMinutes(10));
            return results;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Neshan search exception for term '{Term}'", cleaned);
            return [];
        }
    }

    public async Task<DistanceMeasurement> CalculateDistanceAsync(
        double originLat,
        double originLng,
        double destLat,
        double destLng,
        string? vehicleTypeOverride = null,
        string? modeOverride = null,
        CancellationToken cancellationToken = default)
    {
        var haversineKm = (decimal)GeoMath.HaversineKm(originLat, originLng, destLat, destLng);
        var settings = await GetLocationConfigAsync(cancellationToken);

        var mode = string.IsNullOrWhiteSpace(modeOverride) ? settings.DistanceMode : modeOverride.Trim();
        var vehicle = string.IsNullOrWhiteSpace(vehicleTypeOverride)
            ? settings.VehicleType
            : vehicleTypeOverride.Trim().ToLowerInvariant();
        if (vehicle != "car") vehicle = "motorcycle";

        if (string.Equals(mode, "Haversine", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(settings.ServiceApiKey))
        {
            return new DistanceMeasurement(
                DistanceKm: Math.Round(haversineKm, 2, MidpointRounding.AwayFromZero),
                DurationMinutes: EstimateMinutesFromHaversine(haversineKm, vehicle),
                Source: string.Equals(mode, "Haversine", StringComparison.OrdinalIgnoreCase) ? "Haversine" : "HaversineFallback");
        }

        var cacheKey = string.Create(
            CultureInfo.InvariantCulture,
            $"neshan:dm:{vehicle}:{originLat:F4},{originLng:F4}->{destLat:F4},{destLng:F4}");

        if (_cache.TryGetValue<DistanceMeasurement>(cacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"https://api.neshan.org/v1/distance-matrix?type={vehicle}&origins={originLat:0.######},{originLng:0.######}&destinations={destLat:0.######},{destLng:0.######}");

            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Api-Key", settings.ServiceApiKey);

            using var res = await _httpClient.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("Neshan distance-matrix HTTP {Status} — falling back to Haversine", (int)res.StatusCode);
                return FallbackMeasurement(haversineKm, vehicle);
            }

            var body = await res.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);

            if (doc.RootElement.TryGetProperty("rows", out var rowsEl) &&
                rowsEl.ValueKind == JsonValueKind.Array &&
                rowsEl.GetArrayLength() > 0)
            {
                var firstRow = rowsEl[0];
                if (firstRow.TryGetProperty("elements", out var elemsEl) &&
                    elemsEl.ValueKind == JsonValueKind.Array &&
                    elemsEl.GetArrayLength() > 0)
                {
                    var elem = elemsEl[0];
                    var elemStatus = TryGetString(elem, "status");
                    if (string.Equals(elemStatus, "Ok", StringComparison.OrdinalIgnoreCase) &&
                        elem.TryGetProperty("distance", out var distEl) &&
                        TryGetDouble(distEl, "value") is double meters)
                    {
                        var km = Math.Round((decimal)(meters / 1000.0), 2, MidpointRounding.AwayFromZero);
                        int? mins = null;
                        if (elem.TryGetProperty("duration", out var durEl) &&
                            TryGetDouble(durEl, "value") is double secs)
                        {
                            mins = Math.Max(1, (int)Math.Ceiling(secs / 60.0));
                        }

                        var measured = new DistanceMeasurement(
                            DistanceKm: km,
                            DurationMinutes: mins,
                            Source: vehicle == "car" ? "NeshanCar" : "NeshanMotorcycle");

                        _cache.Set(cacheKey, measured, TimeSpan.FromMinutes(30));
                        return measured;
                    }
                }
            }

            return FallbackMeasurement(haversineKm, vehicle);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Neshan distance-matrix failed — falling back to Haversine");
            return FallbackMeasurement(haversineKm, vehicle);
        }
    }

    public async Task<NeshanTestResultDto> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        var settings = await GetLocationConfigAsync(cancellationToken);
        var hasWeb = !string.IsNullOrWhiteSpace(settings.WebMapKey);
        var hasService = !string.IsNullOrWhiteSpace(settings.ServiceApiKey);

        if (!hasService)
        {
            return new NeshanTestResultDto(
                Ok: false,
                ServiceKeyConfigured: false,
                WebMapKeyConfigured: hasWeb,
                Message: "کلید وب‌سرویس نشان (service.xxxx) ثبت نشده است. لطفاً ابتدا آن را از platform.neshan.org وارد و ذخیره کنید.");
        }

        var testLat = settings.CafeLatitude ?? DefaultTehranLat;
        var testLng = settings.CafeLongitude ?? DefaultTehranLng;

        // Bypass cache for live admin test
        var cacheKey = $"neshan:rev:{testLat.ToString("F4", CultureInfo.InvariantCulture)}:{testLng.ToString("F4", CultureInfo.InvariantCulture)}";
        _cache.Remove(cacheKey);

        var rev = await ReverseGeocodeAsync(testLat, testLng, cancellationToken);
        if (!rev.Success)
        {
            return new NeshanTestResultDto(
                Ok: false,
                ServiceKeyConfigured: true,
                WebMapKeyConfigured: hasWeb,
                Message: rev.ErrorMessage ?? "اتصال به وب‌سرویس نشان ناموفق بود.");
        }

        return new NeshanTestResultDto(
            Ok: true,
            ServiceKeyConfigured: true,
            WebMapKeyConfigured: hasWeb,
            Message: hasWeb
                ? "اتصال به وب‌سرویس نشان برقرار است و کلید نقشه وب نیز تنظیم شده است."
                : "وب‌سرویس نشان متصل شد! برای نمایش نقشه فارسی نشان در مرورگر، کلید نقشه وب (web.xxxx) را هم وارد کنید.",
            SampleAddress: rev.FormattedAddress,
            SampleTehranZone: rev.TehranZone);
    }

    private static DistanceMeasurement FallbackMeasurement(decimal haversineKm, string vehicle) => new(
        DistanceKm: Math.Round(haversineKm, 2, MidpointRounding.AwayFromZero),
        DurationMinutes: EstimateMinutesFromHaversine(haversineKm, vehicle),
        Source: "HaversineFallback");

    private static int EstimateMinutesFromHaversine(decimal km, string vehicle)
    {
        // Conservative Tehran urban speed heuristic: ~18 km/h motorcycle, ~14 km/h car, road factor ~1.3
        var roadApproxKm = (double)km * 1.3;
        var speedKmH = vehicle == "car" ? 14.0 : 18.0;
        return Math.Max(5, (int)Math.Ceiling((roadApproxKm / speedKmH) * 60.0));
    }

    private async Task<LocationConfigSnapshot> GetLocationConfigAsync(CancellationToken cancellationToken)
    {
        var s = await _dbContext.SiteSettings
            .AsNoTracking()
            .Select(x => new LocationConfigSnapshot(
                x.CafeLatitude,
                x.CafeLongitude,
                x.NeshanWebMapKey,
                x.NeshanServiceApiKey,
                x.DeliveryDistanceCalculationMode,
                x.DeliveryVehicleType,
                x.DefaultDeliveryRadiusKm))
            .FirstOrDefaultAsync(cancellationToken);

        return s ?? new LocationConfigSnapshot(null, null, string.Empty, string.Empty, "NeshanWithFallback", "motorcycle", 4.0m);
    }

    private sealed record LocationConfigSnapshot(
        double? CafeLatitude,
        double? CafeLongitude,
        string WebMapKey,
        string ServiceApiKey,
        string DistanceMode,
        string VehicleType,
        decimal DefaultRadiusKm);

    private static string? TryGetString(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var val)) return null;
        return val.ValueKind switch
        {
            JsonValueKind.String => val.GetString(),
            JsonValueKind.Number => val.GetRawText(),
            _ => null,
        };
    }

    private static bool? TryGetBool(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var val)) return null;
        return val.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    private static double? TryGetDouble(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var val)) return null;
        if (val.ValueKind == JsonValueKind.Number && val.TryGetDouble(out var d)) return d;
        if (val.ValueKind == JsonValueKind.String &&
            double.TryParse(val.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return null;
    }

    private static string Truncate(string s) => s.Length <= 240 ? s : s[..240];
}
