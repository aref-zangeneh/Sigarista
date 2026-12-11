using System.Text.Json;

namespace Sugarista.Domain.MultiTenancy;

/// <summary>
/// Canonical catalog of SaaS platform modules that SuperAdmin can toggle ON/OFF
/// per <see cref="SubscriptionPlan"/>.
/// </summary>
public static class SaasFeatureCatalog
{
    public sealed record FeatureDefinition(string Key, string LabelFa, string DescriptionFa, bool DefaultInFree);

    public static readonly IReadOnlyList<FeatureDefinition> All =
    [
        new("menu", "منوی دیجیتال آنلاین", "نمایش منوی دیجیتال، سبد خرید و ثبت سفارش آنلاین مشتری", true),
        new("pos", "صندوق و POS", "ثبت سفارش سریع، میزها، فیش چاپی و پرداخت در محل", true),
        new("inventory", "انبار و موجودی", "مدیریت مواد اولیه، انبارها و هشدار کمبود موجودی", true),
        new("accounting", "حسابداری و دفاتر مالی", "سند حسابداری خودکار، شیفت صندوق، سود و زیان", false),
        new("costControl", "کاست کنترل و بهای تمام‌شده", "محاسبه دقیق بهای تمام‌شده، رسپی و حاشیه سود", false),
        new("smartPackaging", "بسته‌بندی هوشمند", "قوانین خودکار بسته‌بندی بیرون‌بر و مصرف انبار", false),
        new("hr", "منابع انسانی و حضورغیاب", "ثبت ورود/خروج پرسنل، شیفت‌ها و محاسبه حقوق", false),
        new("loyalty", "باشگاه مشتریان و کیف پول", "امتیاز، سطح‌بندی، اشتراک ماهانه و کیف پول مشتری", false),
        new("sms", "مرکز پیامک و کمپین", "ارسال پیامک انبوه، پیامک یادآوری و بازگشت مشتری", false),
        new("affiliates", "بازاریاب و افیلیت", "لینک اختصاصی بازاریاب، کد تخفیف و پورسانت", false),
        new("blog", "مجله و بلاگ سئو", "انتشار مقالات کافه با سئو اختصاصی", false),
        new("maintenance", "نگهداری و تعمیرات تجهیزات", "زمان‌بندی سرویس دستگاه‌ها و یادآوری خودکار", false),
        new("contentPlanning", "تقویم محتوا", "برنامه‌ریزی محتوای شبکه‌های اجتماعی و یادآورها", false),
    ];

    public static Dictionary<string, bool> ParseFeatures(string? json)
    {
        var result = All.ToDictionary(f => f.Key, f => f.DefaultInFree, StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json))
        {
            return result;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, bool>>(json);
            if (parsed is not null)
            {
                foreach (var (key, value) in parsed)
                {
                    result[key] = value;
                }
            }
        }
        catch
        {
            // Fall back to safe defaults if malformed
        }

        return result;
    }

    public static string SerializeFeatures(IDictionary<string, bool>? features)
    {
        var normalized = All.ToDictionary(f => f.Key, f => f.DefaultInFree, StringComparer.OrdinalIgnoreCase);
        if (features is not null)
        {
            foreach (var (key, value) in features)
            {
                if (!string.IsNullOrWhiteSpace(key))
                {
                    normalized[key.Trim()] = value;
                }
            }
        }

        return JsonSerializer.Serialize(normalized);
    }
}
