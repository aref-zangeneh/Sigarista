using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Sugarista.Application.Locations;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;
using Sugarista.Infrastructure.Locations;

namespace Sugarista.Application.UnitTests.Locations;

public class DeliveryEligibilityAndNeshanTests
{
    private static readonly Guid CakesCategoryId = Guid.NewGuid();
    private static readonly Guid HotDrinksCategoryId = Guid.NewGuid();
    private static readonly Guid EspressoItemId = Guid.NewGuid();
    private static readonly Guid CroissantItemId = Guid.NewGuid();
    private static readonly Guid SpecialIcedItemId = Guid.NewGuid();

    [Fact]
    public void GeoMath_Haversine_Polygon_And_TehranZoneParsing_AreAccurate()
    {
        // Azadi Square (35.6997, 51.3380) to Vanak Square (35.7575, 51.4099) ~ 9.1 km straight-line
        var km = GeoMath.HaversineKm(35.6997, 51.3380, 35.7575, 51.4099);
        Assert.InRange(km, 8.5, 9.7);

        // Simple bounding polygon around Yousef Abad
        var poly = new List<GeoPoint>
        {
            new(35.720, 51.395),
            new(35.745, 51.395),
            new(35.745, 51.420),
            new(35.720, 51.420),
        };
        Assert.True(GeoMath.IsPointInPolygon(35.733, 51.407, poly));
        Assert.False(GeoMath.IsPointInPolygon(35.700, 51.338, poly));

        // Persian & Arabic digit / district parsing
        Assert.Equal(6, GeoMath.ParseTehranZone("۶"));
        Assert.Equal(2, GeoMath.ParseTehranZone("منطقه ۲ تهران"));
        Assert.Equal(22, GeoMath.ParseTehranZone("22"));
        Assert.Null(GeoMath.ParseTehranZone("25"));
        Assert.Equal(22, GeoMath.TehranDistricts.Count);
    }

    [Fact]
    public void Evaluate_RadiusRestriction_AllowsInside4Km_BlocksOutside4Km()
    {
        var rules = new DeliveryMethodRules
        {
            RestrictionMode = "Radius",
            MaxRadiusKm = 4.0m,
            FreeDeliveryThreshold = 500_000m,
        };
        var method = new DeliveryMethod(
            "پیک سریع کافه", "Cafe Express", 60_000m, null, 1, true,
            DeliveryFulfillmentType.Courier, isAvailableOnline: true, requiresAddress: true, requiresCustomerLogin: true,
            rulesJson: rules.Serialize());

        var cart = new[]
        {
            new DeliveryCartItemInput(EspressoItemId, HotDrinksCategoryId, "اسپرسو", "نوشیدنی گرم", 2, 300_000m),
        };
        var dest = new DeliveryDestinationInput(35.73, 51.41, 6, "یوسف‌آباد", "تهران، یوسف‌آباد");

        // Inside 4 km -> eligible, fee 60,000, free delivery remaining 200,000
        var inside = DeliveryEligibilityEngine.Evaluate(
            method, cart, 300_000m, dest, new DistanceMeasurement(2.7m, 14, "NeshanMotorcycle"),
            hasCafeCoordinates: true, globalDefaultRadiusKm: 4m, isCustomerAuthenticated: true);
        Assert.True(inside.IsEligible);
        Assert.Equal(60_000m, inside.ComputedFee);
        Assert.Equal(200_000m, inside.FreeDeliveryRemaining);

        // Outside 4 km (5.8 km) -> blocked with OUT_OF_RADIUS
        var outside = DeliveryEligibilityEngine.Evaluate(
            method, cart, 300_000m, dest, new DistanceMeasurement(5.8m, 26, "NeshanMotorcycle"),
            hasCafeCoordinates: true, globalDefaultRadiusKm: 4m, isCustomerAuthenticated: true);
        Assert.False(outside.IsEligible);
        Assert.Equal("OUT_OF_RADIUS", outside.IneligibleReasonCode);
        Assert.Contains("۵.۸", outside.IneligibleMessage);
    }

    [Fact]
    public void Evaluate_HybridCakesCourier_FlagsHotDrinksInMixedCart_AndAppliesZoneOverride()
    {
        var rules = new DeliveryMethodRules
        {
            RestrictionMode = "TehranZones",
            AllowedTehranZones = [1, 2, 3, 6],
            ZoneOverrides =
            [
                new TehranZoneRuleOverride { Zone = 2, Enabled = true, Fee = 95_000m, MinOrderAmount = 250_000m, EstimatedMinutes = 45 },
            ],
            CategoryRuleMode = "AllowOnly",
            CategoryIds = [CakesCategoryId],
            AllowedMenuItemIds = [SpecialIcedItemId],
        };
        var cakesCourier = new DeliveryMethod(
            "پیک اختصاصی کیک و دسر", "Cake Courier", 75_000m, null, 2, true,
            DeliveryFulfillmentType.Courier, isAvailableOnline: true, requiresAddress: true, requiresCustomerLogin: true,
            rulesJson: rules.Serialize());

        var destZone2 = new DeliveryDestinationInput(35.780, 51.375, 2, "سعادت‌آباد", "تهران، سعادت‌آباد");
        var dist8Km = new DistanceMeasurement(8.2m, 32, "NeshanCar");

        // 1) Mixed cart: Cake + Hot Espresso -> blocked specifically on Espresso with smart unlock flag!
        var mixedCart = new[]
        {
            new DeliveryCartItemInput(CroissantItemId, CakesCategoryId, "کیک شکلاتی", "کیک و دسر", 1, 320_000m),
            new DeliveryCartItemInput(EspressoItemId, HotDrinksCategoryId, "اسپرسو دبل", "نوشیدنی گرم", 1, 180_000m),
        };
        var mixedRes = DeliveryEligibilityEngine.Evaluate(
            cakesCourier, mixedCart, 500_000m, destZone2, dist8Km,
            hasCafeCoordinates: true, globalDefaultRadiusKm: 4m, isCustomerAuthenticated: true);

        Assert.False(mixedRes.IsEligible);
        Assert.Equal("ITEMS_NOT_ALLOWED", mixedRes.IneligibleReasonCode);
        Assert.Single(mixedRes.RestrictedItems);
        Assert.Equal(EspressoItemId, mixedRes.RestrictedItems[0].MenuItemId);
        Assert.Equal(1, mixedRes.DeliverableItemsCount);
        Assert.True(mixedRes.CanRemoveRestrictedItemsToUnlock);

        // 2) After removing Hot Espresso (keeping Cake + explicitly allowed SpecialIcedItem) -> Eligible with Zone 2 override fee 95,000!
        var cleanCart = new[]
        {
            new DeliveryCartItemInput(CroissantItemId, CakesCategoryId, "کیک شکلاتی", "کیک و دسر", 1, 320_000m),
            new DeliveryCartItemInput(SpecialIcedItemId, HotDrinksCategoryId, "کلد برو بطری", "نوشیدنی گرم", 1, 200_000m),
        };
        var cleanRes = DeliveryEligibilityEngine.Evaluate(
            cakesCourier, cleanCart, 520_000m, destZone2, dist8Km,
            hasCafeCoordinates: true, globalDefaultRadiusKm: 4m, isCustomerAuthenticated: true);

        Assert.True(cleanRes.IsEligible);
        Assert.Equal(95_000m, cleanRes.ComputedFee);
        Assert.Contains("منطقه ۲", cleanRes.MatchedZoneLabel);

        // 3) Uncovered Tehran zone (Zone 18) -> ZONE_NOT_COVERED
        var destZone18 = new DeliveryDestinationInput(35.650, 51.310, 18, "یافت‌آباد", "تهران، یافت‌آباد");
        var uncoveredRes = DeliveryEligibilityEngine.Evaluate(
            cakesCourier, cleanCart, 520_000m, destZone18, new DistanceMeasurement(15m, 55, "NeshanCar"),
            hasCafeCoordinates: true, globalDefaultRadiusKm: 4m, isCustomerAuthenticated: true);
        Assert.False(uncoveredRes.IsEligible);
        Assert.Equal("ZONE_NOT_COVERED", uncoveredRes.IneligibleReasonCode);
    }

    [Fact]
    public void Evaluate_CustomPolygonArea_MatchesAndOverridesFee()
    {
        var rules = new DeliveryMethodRules
        {
            RestrictionMode = "TehranZones",
            AllowedTehranZones = [],
            CustomAreas =
            [
                new CustomDeliveryAreaRule
                {
                    Id = "vip-north",
                    Name = "محدوده ویژه یوسف‌آباد",
                    Type = "polygon",
                    Enabled = true,
                    Fee = 40_000m,
                    Points =
                    [
                        new GeoPoint(35.720, 51.395),
                        new GeoPoint(35.745, 51.395),
                        new GeoPoint(35.745, 51.420),
                        new GeoPoint(35.720, 51.420),
                    ],
                },
            ],
        };
        var method = new DeliveryMethod(
            "پیک محله", "Local", 70_000m, null, 1, true,
            DeliveryFulfillmentType.Courier, true, true, true, rules.Serialize());

        var cart = new[] { new DeliveryCartItemInput(CroissantItemId, CakesCategoryId, "کروسان", "کیک", 1, 200_000m) };
        var inside = DeliveryEligibilityEngine.Evaluate(
            method, cart, 200_000m,
            new DeliveryDestinationInput(35.732, 51.408, null, null, "تهران"),
            new DistanceMeasurement(1.2m, 8, "Haversine"),
            true, 4m, true);

        Assert.True(inside.IsEligible);
        Assert.Equal(40_000m, inside.ComputedFee);
        Assert.Equal("محدوده ویژه یوسف‌آباد", inside.MatchedZoneLabel);
    }

    [Fact]
    public async Task NeshanMapService_ParsesReverse_Search_DistanceMatrix_AndFallsBackOn500()
    {
        var dbOpts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"neshan-test-{Guid.NewGuid():N}")
            .Options;
        await using var db = new ApplicationDbContext(dbOpts);
        db.SiteSettings.Add(new Domain.Entities.SiteSettings
        {
            CafeName = "شوگریستا",
            CafeLatitude = 35.7320,
            CafeLongitude = 51.4080,
            NeshanWebMapKey = "web.demo-key",
            NeshanServiceApiKey = "service.demo-secret",
            DeliveryDistanceCalculationMode = "NeshanWithFallback",
            DeliveryVehicleType = "motorcycle",
        });
        await db.SaveChangesAsync();

        var failDistanceMatrix = false;
        var reverseHits = 0;

        var handler = new StubHttpMessageHandler(req =>
        {
            Assert.Equal("service.demo-secret", req.Headers.GetValues("Api-Key").Single());
            var url = req.RequestUri!.ToString();

            if (url.Contains("/v5/reverse"))
            {
                reverseHits++;
                return JsonResponse("""
                {
                  "status": "OK",
                  "formatted_address": "تهران، یوسف‌آباد، خیابان اسدآبادی",
                  "neighbourhood": "یوسف‌آباد",
                  "city": "تهران",
                  "state": "تهران",
                  "route_name": "اسدآبادی",
                  "municipality_zone": "6",
                  "in_traffic_zone": false,
                  "in_odd_even_zone": true
                }
                """);
            }

            if (url.Contains("/v1/search"))
            {
                return JsonResponse("""
                {
                  "count": 1,
                  "items": [
                    {
                      "title": "میدان ونک",
                      "address": "تهران، ونک",
                      "neighbourhood": "ونک",
                      "region": "تهران",
                      "location": { "x": 51.4099, "y": 35.7575 }
                    }
                  ]
                }
                """);
            }

            if (url.Contains("/v1/distance-matrix"))
            {
                if (failDistanceMatrix)
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }
                return JsonResponse("""
                {
                  "status": "Ok",
                  "rows": [
                    {
                      "elements": [
                        {
                          "status": "Ok",
                          "distance": { "value": 3450, "text": "۳.۵ کیلومتر" },
                          "duration": { "value": 720, "text": "۱۲ دقیقه" }
                        }
                      ]
                    }
                  ]
                }
                """);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var httpClient = new HttpClient(handler);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var svc = new NeshanMapService(httpClient, db, cache, NullLogger<NeshanMapService>.Instance);

        // 1) Reverse Geocode + caching
        var rev1 = await svc.ReverseGeocodeAsync(35.73201, 51.40801);
        var rev2 = await svc.ReverseGeocodeAsync(35.73202, 51.40802);
        Assert.True(rev1.Success);
        Assert.Equal(6, rev1.TehranZone);
        Assert.Equal("یوسف‌آباد", rev1.Neighbourhood);
        Assert.True(rev1.InOddEvenZone);
        Assert.Equal(1, reverseHits); // second call hit 24h memory cache!
        Assert.Equal(rev1.FormattedAddress, rev2.FormattedAddress);

        // 2) Search
        var search = await svc.SearchAsync("میدان ونک");
        Assert.Single(search);
        Assert.Equal(35.7575, search[0].Lat);
        Assert.Equal(51.4099, search[0].Lng);

        // 3) Distance Matrix (live road distance)
        var dist = await svc.CalculateDistanceAsync(35.7320, 51.4080, 35.7575, 51.4099);
        Assert.Equal(3.45m, dist.DistanceKm);
        Assert.Equal(12, dist.DurationMinutes);
        Assert.Equal("NeshanMotorcycle", dist.Source);

        // 4) Graceful Haversine fallback when Neshan returns HTTP 500
        failDistanceMatrix = true;
        var fallback = await svc.CalculateDistanceAsync(35.7320, 51.4080, 35.7800, 51.3750);
        Assert.Equal("HaversineFallback", fallback.Source);
        Assert.True(fallback.DistanceKm > 4.0m);
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }
}
