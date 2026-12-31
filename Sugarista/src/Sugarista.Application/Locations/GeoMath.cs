using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Sugarista.Application.Locations;

public sealed record GeoPoint(double Lat, double Lng);

public sealed record TehranDistrictInfo(
    int Zone,
    string Name,
    string RegionGroup,
    string SampleNeighborhoods);

/// <summary>
/// Pure geographic & Persian normalization utilities for Neshan coordinates,
/// Haversine distance calculation, polygon containment, and Tehran's 22 districts.
/// </summary>
public static partial class GeoMath
{
    private const double EarthRadiusKm = 6371.0088;

    public static readonly IReadOnlyList<TehranDistrictInfo> TehranDistricts =
    [
        new(1,  "منطقه ۱",  "شمال", "تجریش، نیاوران، زعفرانیه، ولنجک، فرمانیه، قیطریه، الهیه، اوین، درکه"),
        new(2,  "منطقه ۲",  "شمال‌غرب", "سعادت‌آباد، شهرک غرب، گیشا، ستارخان، پونک جنوبی، صادقیه، مرزداران"),
        new(3,  "منطقه ۳",  "شمال", "ونک، جردن، میرداماد، پاسداران، دروس، قلهک، زرگنده، ظفر، اختیاریه"),
        new(4,  "منطقه ۴",  "شمال‌شرق", "تهرانپارس، هروی، لویزان، مجیدیه، شمس‌آباد، قنات‌کوثر، حکیمیه، اوقاف"),
        new(5,  "منطقه ۵",  "غرب", "پونک، جنت‌آباد، شهران، شهرزیبا، باغ‌فیض، اکباتان، فردوس، ارم"),
        new(6,  "منطقه ۶",  "مرکز", "یوسف‌آباد، امیرآباد، فاطمی، کریمخان، ولیعصر، آرژانتین، ساعی، بلوار کشاورز"),
        new(7,  "منطقه ۷",  "مرکز", "سهروردی، عباس‌آباد، آپادانا، بهار، مطهری، سیدخندان، نامجو، هفت‌تیر"),
        new(8,  "منطقه ۸",  "شرق", "نارمک، هفت‌حوض، مدائن، فدک، وحیدیه، مجیدیه جنوبی، رسالت"),
        new(9,  "منطقه ۹",  "غرب", "مهرآباد، استاد معین، آزادی، دستغیب، شمشیرى"),
        new(10, "منطقه ۱۰", "مرکز‌غرب", "سلسبیل، کارون، جیحون، بریانک، هاشمی، نواب"),
        new(11, "منطقه ۱۱", "مرکز", "انقلاب، جمهوری، منیریه، امیریه، حر، پاستور، میدان راه آهن"),
        new(12, "منطقه ۱۲", "مرکز", "بازار بزرگ، بهارستان، فردوسی، لاله‌زار، سنگلج، عودلاجان، پامنار"),
        new(13, "منطقه ۱۳", "شرق", "پیروزی، نیروی هوایی، تهران‌نو، دماوند، سی‌متری نیروی هوایی"),
        new(14, "منطقه ۱۴", "شرق", "نبرد، شکوفه، پرستار، آهنگ، دولاب، قصرفیروزه، افراسیابی"),
        new(15, "منطقه ۱۵", "جنوب‌شرق", "افسریه، مشیریه، مسعودیه، کیانشهر، خاوران، اتابک"),
        new(16, "منطقه ۱۶", "جنوب", "نازی‌آباد، خزانه، جوادیه، یاخچی‌آباد، علی‌آباد"),
        new(17, "منطقه ۱۷", "جنوب‌غرب", "آذری، ابوذر، فلاح، یافت‌آباد شرقی، امامزاده حسن"),
        new(18, "منطقه ۱۸", "جنوب‌غرب", "یافت‌آباد، شادآباد، شهرک ولیعصر، خلیج فارس، تولید دارو"),
        new(19, "منطقه ۱۹", "جنوب", "خانی‌آباد نو، عبدل‌آباد، شریعتی، نعمت‌آباد، دولتخواه"),
        new(20, "منطقه ۲۰", "جنوب", "شهرری، دولت‌آباد، دیلمان، ظهیرآباد، ابن‌بابویه"),
        new(21, "منطقه ۲۱", "غرب", "تهرانسر، شهرک آزادی، ویلاشهر، وردآورد، چیتگر جنوبی"),
        new(22, "منطقه ۲۲", "شمال‌غرب", "دریاچه چیتگر، شهرک راه‌آهن، دهکده المپیک، کوهک، زیبادشت"),
    ];

    public static double HaversineKm(double lat1, double lng1, double lat2, double lng2)
    {
        var dLat = DegreesToRadians(lat2 - lat1);
        var dLng = DegreesToRadians(lng2 - lng1);
        var rLat1 = DegreesToRadians(lat1);
        var rLat2 = DegreesToRadians(lat2);

        var sinLat = Math.Sin(dLat / 2.0);
        var sinLng = Math.Sin(dLng / 2.0);
        var a = sinLat * sinLat + Math.Cos(rLat1) * Math.Cos(rLat2) * sinLng * sinLng;
        var c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0.0, 1.0 - a)));
        return Math.Round(EarthRadiusKm * c, 3, MidpointRounding.AwayFromZero);
    }

    private static double DegreesToRadians(double deg) => deg * (Math.PI / 180.0);

    /// <summary>Ray-casting point-in-polygon check (requires at least 3 vertices).</summary>
    public static bool IsPointInPolygon(double lat, double lng, IReadOnlyList<GeoPoint>? polygon)
    {
        if (polygon is null || polygon.Count < 3)
        {
            return false;
        }

        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var yi = polygon[i].Lat;
            var xi = polygon[i].Lng;
            var yj = polygon[j].Lat;
            var xj = polygon[j].Lng;

            var intersect = ((yi > lat) != (yj > lat))
                && (lng < (xj - xi) * (lat - yi) / ((yj - yi) == 0 ? 1e-12 : (yj - yi)) + xi);
            if (intersect)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    public static string NormalizePersianText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input.Trim())
        {
            var mapped = ch switch
            {
                'ي' or 'ى' => 'ی',
                'ك' => 'ک',
                'ة' => 'ه',
                'أ' or 'إ' or 'آ' => 'ا',
                '\u200C' => ' ', // ZWNJ -> space
                >= '۰' and <= '۹' => (char)('0' + (ch - '۰')),
                >= '٠' and <= '٩' => (char)('0' + (ch - '٠')),
                _ => char.ToLowerInvariant(ch),
            };
            sb.Append(mapped);
        }

        return MultiSpaceRegex().Replace(sb.ToString(), " ").Trim();
    }

    public static int? ParseTehranZone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var normalized = NormalizePersianText(raw);
        var match = DigitsRegex().Match(normalized);
        if (!match.Success)
        {
            return null;
        }

        if (int.TryParse(match.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var zone)
            && zone >= 1 && zone <= 22)
        {
            return zone;
        }

        return null;
    }

    public static string BuildNeshanNavigationUrl(double lat, double lng)
    {
        var latStr = lat.ToString("0.######", CultureInfo.InvariantCulture);
        var lngStr = lng.ToString("0.######", CultureInfo.InvariantCulture);
        return $"https://nshn.ir/maps?destination={latStr},{lngStr}&type=drive";
    }

    public static string BuildNeshanShareUrl(double lat, double lng)
    {
        var latStr = lat.ToString("0.######", CultureInfo.InvariantCulture);
        var lngStr = lng.ToString("0.######", CultureInfo.InvariantCulture);
        return $"https://neshan.org/maps/share/{latStr},{lngStr}";
    }

    public static string BuildGoogleMapsNavigationUrl(double lat, double lng)
    {
        var latStr = lat.ToString("0.######", CultureInfo.InvariantCulture);
        var lngStr = lng.ToString("0.######", CultureInfo.InvariantCulture);
        return $"https://www.google.com/maps/dir/?api=1&destination={latStr},{lngStr}&travelmode=driving";
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();
}
