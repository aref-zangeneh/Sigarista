using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.ContentPlanning;

public static class ContentPlanningSeeder
{
    public static async Task<ContentModuleSetting> EnsureDefaultsAsync(
        IApplicationDbContext db,
        CancellationToken ct = default)
    {
        var setting = await db.ContentModuleSettings.FirstOrDefaultAsync(ct);
        var changed = false;

        if (!await db.OccasionCategories.AnyAsync(ct))
        {
            var categories = new[]
            {
                new OccasionCategory { Name = "مناسبت رسمی و ملی", Slug = "national", ColorHex = "#2563eb", IconKey = "flag", IsSystem = true, SortOrder = 1 },
                new OccasionCategory { Name = "مناسبت مذهبی", Slug = "religious", ColorHex = "#0d9488", IconKey = "moon", IsSystem = true, SortOrder = 2 },
                new OccasionCategory { Name = "مناسبت بین‌المللی", Slug = "international", ColorHex = "#7c3aed", IconKey = "globe", IsSystem = true, SortOrder = 3 },
                new OccasionCategory { Name = "صنعت قهوه و کافه", Slug = "coffee-cafe", ColorHex = "#92400e", IconKey = "coffee", IsSystem = true, SortOrder = 4 },
                new OccasionCategory { Name = "مناسبت اختصاصی کافه", Slug = "cafe-exclusive", ColorHex = "#d97706", IconKey = "star", IsSystem = true, SortOrder = 5 },
                new OccasionCategory { Name = "کمپین تبلیغاتی", Slug = "campaign", ColorHex = "#e11d48", IconKey = "megaphone", IsSystem = true, SortOrder = 6 },
                new OccasionCategory { Name = "رویداد داخلی", Slug = "internal", ColorHex = "#475569", IconKey = "users", IsSystem = true, SortOrder = 7 },
                new OccasionCategory { Name = "تولید و انتشار محتوا", Slug = "content-production", ColorHex = "#0284c7", IconKey = "camera", IsSystem = true, SortOrder = 8 },
                new OccasionCategory { Name = "فروش و تخفیف", Slug = "sales-discount", ColorHex = "#16a34a", IconKey = "tag", IsSystem = true, SortOrder = 9 },
            };
            db.OccasionCategories.AddRange(categories);
            changed = true;
        }

        if (!await db.ContentTypeDefinitions.AnyAsync(ct))
        {
            var types = new[]
            {
                new ContentTypeDefinition { Name = "پست اینستاگرام", Slug = "instagram-post", DefaultPlatform = "Instagram", ColorHex = "#e1306c", IsSystem = true, SortOrder = 1 },
                new ContentTypeDefinition { Name = "استوری اینستاگرام", Slug = "instagram-story", DefaultPlatform = "Instagram", ColorHex = "#f56040", IsSystem = true, SortOrder = 2 },
                new ContentTypeDefinition { Name = "ریلز اینستاگرام", Slug = "instagram-reel", DefaultPlatform = "Instagram", ColorHex = "#833ab4", IsSystem = true, SortOrder = 3 },
                new ContentTypeDefinition { Name = "کاروسل اینستاگرام", Slug = "instagram-carousel", DefaultPlatform = "Instagram", ColorHex = "#c13584", IsSystem = true, SortOrder = 4 },
                new ContentTypeDefinition { Name = "مقاله وبلاگ سایت", Slug = "website-blog", DefaultPlatform = "Website", ColorHex = "#0284c7", IsSystem = true, SortOrder = 5 },
                new ContentTypeDefinition { Name = "بنر وب‌سایت", Slug = "website-banner", DefaultPlatform = "Website", ColorHex = "#2563eb", IsSystem = true, SortOrder = 6 },
                new ContentTypeDefinition { Name = "کمپین پیامکی", Slug = "sms-campaign", DefaultPlatform = "SMS", ColorHex = "#16a34a", IsSystem = true, SortOrder = 7 },
                new ContentTypeDefinition { Name = "محتوای تبلیغاتی", Slug = "promotional-content", DefaultPlatform = "Multi", ColorHex = "#d97706", IsSystem = true, SortOrder = 8 },
                new ContentTypeDefinition { Name = "عکاسی محصول و فضا", Slug = "photography", DefaultPlatform = "Production", ColorHex = "#475569", IsSystem = true, SortOrder = 9 },
                new ContentTypeDefinition { Name = "تولید ویدیو", Slug = "video-production", DefaultPlatform = "Production", ColorHex = "#7c3aed", IsSystem = true, SortOrder = 10 },
            };
            db.ContentTypeDefinitions.AddRange(types);
            changed = true;
        }

        ContentSmsTemplate? defaultTemplate = null;
        if (!await db.ContentSmsTemplates.AnyAsync(ct))
        {
            defaultTemplate = new ContentSmsTemplate
            {
                Name = "یادآوری پیش‌فرض مناسبت",
                Code = "occasion-default",
                Category = "Occasion",
                Body = "یادآوری {CafeName}: تا مناسبت {OccasionTitle} فقط {DaysRemaining} روز باقی مانده است ({EventDate}). لطفاً برنامه تولید محتوا را بررسی کنید."
            };
            db.ContentSmsTemplates.AddRange(
                defaultTemplate,
                new ContentSmsTemplate
                {
                    Name = "یادآوری تحویل وظیفه",
                    Code = "task-due",
                    Category = "Task",
                    Body = "سلام {AssigneeName}، یادآوری وظیفه «{TaskTitle}» برای {OccasionTitle}. مهلت انجام: {DueDate} ({DaysRemaining} روز باقی‌مانده)."
                },
                new ContentSmsTemplate
                {
                    Name = "یادآوری بررسی و انتشار محتوا",
                    Code = "content-publish",
                    Category = "Content",
                    Body = "یادآوری انتشار محتوا در {CafeName}: «{TaskTitle}» ({CampaignName}) در تاریخ {DueDate} زمان‌بندی شده است."
                },
                new ContentSmsTemplate
                {
                    Name = "یادآوری شروع کمپین",
                    Code = "campaign-start",
                    Category = "Campaign",
                    Body = "یادآوری کمپین «{CampaignName}» در {CafeName}: شروع کمپین در {EventDate} ({DaysRemaining} روز دیگر)."
                }
            );
            changed = true;
        }

        if (setting is null)
        {
            setting = new ContentModuleSetting
            {
                IsEnabled = true,
                SmsRemindersEnabled = true,
                TimeZoneId = "Asia/Tehran",
                DefaultCalendarType = "Jalali",
                DefaultSendTime = "10:00",
                DefaultLeadDaysJson = "[14,7,3,1,0]",
                DefaultSmsTemplateId = defaultTemplate?.Id,
                MaxRetryCount = 3,
                RetryDelayMinutes = 15,
                TaskRemindersEnabled = true,
                InternalNotificationsEnabled = true,
                DefaultCalendarView = "month",
                RequireApprovalBeforeSchedule = true,
                BlockDeleteLinkedOccasion = true,
                WorkerBatchSize = 25
            };
            db.ContentModuleSettings.Add(setting);
            changed = true;
        }

        if (changed)
        {
            await db.SaveChangesAsync(ct);
        }

        return setting;
    }

    public static async Task<(int Created, int Skipped)> SeedDefaultOccasionsAsync(
        IApplicationDbContext db,
        int? jalaliYear = null,
        CancellationToken ct = default)
    {
        var setting = await EnsureDefaultsAsync(db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var (currentJy, _, _) = ContentPlanningHelpers.ToJalali(DateTimeOffset.UtcNow, tz);
        var targetJy = jalaliYear ?? currentJy;

        var cats = await db.OccasionCategories.AsNoTracking().ToDictionaryAsync(c => c.Slug, c => c.Id, ct);
        Guid Cat(string slug) => cats.TryGetValue(slug, out var id) ? id : cats.Values.First();

        var existingKeys = (await db.Occasions.AsNoTracking().Select(o => o.DedupeKey).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var seeds = new List<(string Title, string Desc, string CatSlug, DateTimeOffset StartUtc, OccasionCalendarSource Source, int? Jm, int? Jd, bool Recurring, ContentPriority Priority, int PrepDays)>
        {
            ("عید نوروز و آغاز سال نو", "شروع سال جدید شمسی و کمپین بهاری کافه", "national", ContentPlanningHelpers.JalaliToUtc(targetJy, 1, 1, tz), OccasionCalendarSource.Jalali, 1, 1, true, ContentPriority.Critical, 21),
            ("روز طبیعت (سیزده‌بدر)", "محتوای پیک‌نیک و نوشیدنی‌های بیرون‌بر بهاری", "national", ContentPlanningHelpers.JalaliToUtc(targetJy, 1, 13, tz), OccasionCalendarSource.Jalali, 1, 13, true, ContentPriority.Medium, 7),
            ("روز معلم", "پیشنهاد ویژه قدردانی از معلمان", "national", ContentPlanningHelpers.JalaliToUtc(targetJy, 2, 12, tz), OccasionCalendarSource.Jalali, 2, 12, true, ContentPriority.Medium, 7),
            ("شب یلدا", "بلندترین شب سال — منوی ویژه انار، دسر یلدایی و تم اختصاصی", "national", ContentPlanningHelpers.JalaliToUtc(targetJy, 9, 30, tz), OccasionCalendarSource.Jalali, 9, 30, true, ContentPriority.Critical, 15),
            ("چهارشنبه‌سوری", "دورهمی گرم پایان سال و نوشیدنی‌های گرم ویژه", "national", ContentPlanningHelpers.JalaliToUtc(targetJy, 12, 24, tz), OccasionCalendarSource.Jalali, 12, 24, true, ContentPriority.High, 10),
            ("روز جهانی قهوه", "مهم‌ترین روز صنعت قهوه — معرفی دانه، دم‌آوری و آفر ویژه", "coffee-cafe", new DateTimeOffset(DateTime.UtcNow.Year, 10, 1, 6, 0, 0, TimeSpan.Zero), OccasionCalendarSource.Gregorian, null, null, true, ContentPriority.Critical, 14),
            ("روز جهانی باریستا", "معرفی تیم باریستاها و پشت‌صحنه بار گرم و سرد", "coffee-cafe", new DateTimeOffset(DateTime.UtcNow.Year, 3, 1, 6, 0, 0, TimeSpan.Zero), OccasionCalendarSource.Gregorian, null, null, true, ContentPriority.High, 10),
            ("روز جهانی چای", "معرفی دمنوش‌ها و چای‌های تخصصی شوگاریستا", "coffee-cafe", new DateTimeOffset(DateTime.UtcNow.Year, 5, 21, 6, 0, 0, TimeSpan.Zero), OccasionCalendarSource.Gregorian, null, null, true, ContentPriority.Medium, 7),
            ("روز جهانی شکلات", "محتوای کیک شکلاتی، هات چاکلت و موکا", "coffee-cafe", new DateTimeOffset(DateTime.UtcNow.Year, 7, 7, 6, 0, 0, TimeSpan.Zero), OccasionCalendarSource.Gregorian, null, null, true, ContentPriority.High, 7),
            ("روز ولنتاین", "پکیج‌های دونفره، دسر ویژه و تم رزگلد", "international", new DateTimeOffset(DateTime.UtcNow.Year, 2, 14, 6, 0, 0, TimeSpan.Zero), OccasionCalendarSource.Gregorian, null, null, true, ContentPriority.Critical, 14),
            ("کریسمس و سال نو میلادی", "نوشیدنی‌های دارچینی، زنجبیلی و فضای زمستانی", "international", new DateTimeOffset(DateTime.UtcNow.Year, 12, 25, 6, 0, 0, TimeSpan.Zero), OccasionCalendarSource.Gregorian, null, null, true, ContentPriority.High, 12),
            ("روز مادر (ولادت حضرت فاطمه — قابل تنظیم سالانه)", "تاریخ قمری متغیر است؛ لطفاً هر سال تاریخ دقیق را بررسی و ویرایش کنید.", "religious", ContentPlanningHelpers.JalaliToUtc(targetJy, 9, 20, tz), OccasionCalendarSource.LunarHijri, null, null, false, ContentPriority.High, 10),
            ("روز پدر (ولادت حضرت علی — قابل تنظیم سالانه)", "تاریخ قمری متغیر است؛ لطفاً هر سال تاریخ دقیق را بررسی و ویرایش کنید.", "religious", ContentPlanningHelpers.JalaliToUtc(targetJy, 10, 13, tz), OccasionCalendarSource.LunarHijri, null, null, false, ContentPriority.High, 10),
            ("روز دختر (ولادت حضرت معصومه — قابل تنظیم سالانه)", "تاریخ قمری متغیر است؛ لطفاً هر سال تاریخ دقیق را بررسی و ویرایش کنید.", "religious", ContentPlanningHelpers.JalaliToUtc(targetJy, 2, 9, tz), OccasionCalendarSource.LunarHijri, null, null, false, ContentPriority.Medium, 7),
            ("آغاز ماه مبارک رمضان (قابل تنظیم سالانه)", "منوی افطار تا سحر و ساعات کاری ویژه رمضان (تاریخ قمری قابل ویرایش)", "religious", ContentPlanningHelpers.JalaliToUtc(targetJy, 12, 1, tz), OccasionCalendarSource.LunarHijri, null, null, false, ContentPriority.High, 14),
            ("عید سعید فطر (قابل تنظیم سالانه)", "پکیج شیرینی و قهوه عید فطر (تاریخ قمری قابل ویرایش)", "religious", ContentPlanningHelpers.JalaliToUtc(targetJy, 1, 10, tz), OccasionCalendarSource.LunarHijri, null, null, false, ContentPriority.High, 10),
        };

        var created = 0;
        var skipped = 0;
        foreach (var s in seeds)
        {
            var dedupeKey = ContentPlanningHelpers.BuildOccasionDedupeKey(s.Title, s.StartUtc, s.Recurring, s.Source, s.Jm, s.Jd, tz);
            if (existingKeys.Contains(dedupeKey))
            {
                skipped++;
                continue;
            }

            existingKeys.Add(dedupeKey);
            db.Occasions.Add(new Occasion
            {
                Title = s.Title,
                Description = s.Desc,
                CategoryId = Cat(s.CatSlug),
                StartDateUtc = s.StartUtc,
                CalendarSource = s.Source,
                JalaliMonth = s.Jm,
                JalaliDay = s.Jd,
                IsRecurringYearly = s.Recurring,
                Priority = s.Priority,
                IsActive = true,
                PrepLeadDays = s.PrepDays,
                DedupeKey = dedupeKey
            });
            created++;
        }

        if (created > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        return (created, skipped);
    }
}
