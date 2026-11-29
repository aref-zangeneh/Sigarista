using System.Globalization;
using System.Text.Json;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.ContentPlanning;

public static class ContentPlanningHelpers
{
    private static readonly PersianCalendar PersianCal = new();
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        var id = string.IsNullOrWhiteSpace(timeZoneId) ? "Asia/Tehran" : timeZoneId.Trim();
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");
            }
            catch
            {
                return TimeZoneInfo.Utc;
            }
        }
    }

    public static (int Year, int Month, int Day) ToJalali(DateTimeOffset utcDate, TimeZoneInfo tz)
    {
        var local = TimeZoneInfo.ConvertTime(utcDate, tz).DateTime;
        return (PersianCal.GetYear(local), PersianCal.GetMonth(local), PersianCal.GetDayOfMonth(local));
    }

    public static string FormatJalaliDate(DateTimeOffset utcDate, TimeZoneInfo tz)
    {
        var (y, m, d) = ToJalali(utcDate, tz);
        return $"{y:0000}/{m:00}/{d:00}";
    }

    public static DateTimeOffset JalaliToUtc(int year, int month, int day, TimeZoneInfo tz, int hour = 9, int minute = 0)
    {
        var maxDay = PersianCal.GetDaysInMonth(year, Math.Clamp(month, 1, 12));
        var safeDay = Math.Clamp(day, 1, maxDay);
        var local = PersianCal.ToDateTime(year, Math.Clamp(month, 1, 12), safeDay, hour, minute, 0, 0);
        var offset = tz.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public static DateTimeOffset CombineLocalDateAndTimeToUtc(DateTimeOffset baseUtc, string sendTimeLocal, TimeZoneInfo tz)
    {
        var local = TimeZoneInfo.ConvertTime(baseUtc, tz).DateTime;
        var (h, m) = ParseTimeOfDay(sendTimeLocal);
        var combined = new DateTime(local.Year, local.Month, local.Day, h, m, 0, DateTimeKind.Unspecified);
        var offset = tz.GetUtcOffset(combined);
        return new DateTimeOffset(combined, offset).ToUniversalTime();
    }

    public static (int Hour, int Minute) ParseTimeOfDay(string? timeStr)
    {
        if (!string.IsNullOrWhiteSpace(timeStr))
        {
            var parts = timeStr.Trim().Split(':');
            if (parts.Length >= 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var m))
            {
                return (Math.Clamp(h, 0, 23), Math.Clamp(m, 0, 59));
            }
        }

        return (10, 0);
    }

    /// <summary>
    /// Resolves the next occurrence UTC date of an occasion on or after <paramref name="fromUtc"/>.
    /// For yearly Jalali occasions, uses JalaliMonth/JalaliDay so dates like Yalda (30 Azar) and Nowruz (1 Farvardin)
    /// stay exact across leap years.
    /// </summary>
    public static DateTimeOffset ResolveNextOccurrenceUtc(Occasion occasion, DateTimeOffset fromUtc, TimeZoneInfo tz)
    {
        if (!occasion.IsRecurringYearly)
        {
            return occasion.StartDateUtc;
        }

        var localNow = TimeZoneInfo.ConvertTime(fromUtc, tz).DateTime;

        if (occasion.CalendarSource == OccasionCalendarSource.Jalali)
        {
            var (curJy, _, _) = ToJalali(fromUtc, tz);
            var origJ = ToJalali(occasion.StartDateUtc, tz);
            var jMonth = occasion.JalaliMonth ?? origJ.Month;
            var jDay = occasion.JalaliDay ?? origJ.Day;

            var candidate = JalaliToUtc(curJy, jMonth, jDay, tz);
            if (TimeZoneInfo.ConvertTime(candidate, tz).Date < localNow.Date)
            {
                candidate = JalaliToUtc(curJy + 1, jMonth, jDay, tz);
            }
            return candidate;
        }

        // Gregorian yearly recurrence
        var origLocal = TimeZoneInfo.ConvertTime(occasion.StartDateUtc, tz).DateTime;
        var year = localNow.Year;
        var daysInMonth = DateTime.DaysInMonth(year, origLocal.Month);
        var localCand = new DateTime(year, origLocal.Month, Math.Min(origLocal.Day, daysInMonth), 9, 0, 0, DateTimeKind.Unspecified);
        if (localCand.Date < localNow.Date)
        {
            year++;
            daysInMonth = DateTime.DaysInMonth(year, origLocal.Month);
            localCand = new DateTime(year, origLocal.Month, Math.Min(origLocal.Day, daysInMonth), 9, 0, 0, DateTimeKind.Unspecified);
        }

        return new DateTimeOffset(localCand, tz.GetUtcOffset(localCand)).ToUniversalTime();
    }

    /// <summary>
    /// Expands recurring occasions into concrete occurrence dates within [rangeStartUtc, rangeEndUtc].
    /// </summary>
    public static List<DateTimeOffset> ExpandOccurrencesInRange(
        Occasion occasion,
        DateTimeOffset rangeStartUtc,
        DateTimeOffset rangeEndUtc,
        TimeZoneInfo tz)
    {
        var results = new List<DateTimeOffset>();
        if (!occasion.IsRecurringYearly)
        {
            if (occasion.StartDateUtc <= rangeEndUtc && (occasion.EndDateUtc ?? occasion.StartDateUtc) >= rangeStartUtc)
            {
                results.Add(occasion.StartDateUtc);
            }
            return results;
        }

        if (occasion.CalendarSource == OccasionCalendarSource.Jalali)
        {
            var (startJy, _, _) = ToJalali(rangeStartUtc, tz);
            var (endJy, _, _) = ToJalali(rangeEndUtc, tz);
            var origJ = ToJalali(occasion.StartDateUtc, tz);
            var jMonth = occasion.JalaliMonth ?? origJ.Month;
            var jDay = occasion.JalaliDay ?? origJ.Day;

            for (var jy = startJy - 1; jy <= endJy + 1; jy++)
            {
                var occ = JalaliToUtc(jy, jMonth, jDay, tz);
                if (occ >= rangeStartUtc.AddDays(-1) && occ <= rangeEndUtc.AddDays(1))
                {
                    results.Add(occ);
                }
            }
            return results;
        }

        var origLocal = TimeZoneInfo.ConvertTime(occasion.StartDateUtc, tz).DateTime;
        for (var gy = rangeStartUtc.Year - 1; gy <= rangeEndUtc.Year + 1; gy++)
        {
            var d = Math.Min(origLocal.Day, DateTime.DaysInMonth(gy, origLocal.Month));
            var localCand = new DateTime(gy, origLocal.Month, d, 9, 0, 0, DateTimeKind.Unspecified);
            var utcCand = new DateTimeOffset(localCand, tz.GetUtcOffset(localCand)).ToUniversalTime();
            if (utcCand >= rangeStartUtc.AddDays(-1) && utcCand <= rangeEndUtc.AddDays(1))
            {
                results.Add(utcCand);
            }
        }

        return results;
    }

    public static string BuildOccasionDedupeKey(string title, DateTimeOffset startDateUtc, bool isRecurringYearly, OccasionCalendarSource source, int? jalaliMonth, int? jalaliDay, TimeZoneInfo tz)
    {
        var normalizedTitle = title.Trim().ToLowerInvariant();
        if (isRecurringYearly && source == OccasionCalendarSource.Jalali)
        {
            var j = ToJalali(startDateUtc, tz);
            return $"{normalizedTitle}|j-rec|{jalaliMonth ?? j.Month:00}-{jalaliDay ?? j.Day:00}";
        }

        var localDate = TimeZoneInfo.ConvertTime(startDateUtc, tz).DateTime;
        if (isRecurringYearly)
        {
            return $"{normalizedTitle}|g-rec|{localDate.Month:00}-{localDate.Day:00}";
        }

        return $"{normalizedTitle}|once|{localDate:yyyy-MM-dd}";
    }

    public static string RenderSmsTemplate(string templateBody, Dictionary<string, string?> values)
    {
        var result = templateBody;
        foreach (var (key, value) in values)
        {
            result = result.Replace("{" + key + "}", value ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
        return result.Trim();
    }

    public static List<Guid> ParseGuidList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<Guid>>(json, JsonOpts) ?? []; }
        catch { return []; }
    }

    public static List<string> ParseStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<string>>(json, JsonOpts) ?? []; }
        catch { return []; }
    }

    public static List<int> ParseIntList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<int>>(json, JsonOpts) ?? []; }
        catch { return []; }
    }

    public static string SerializeJson<T>(T value) => JsonSerializer.Serialize(value, JsonOpts);
}
