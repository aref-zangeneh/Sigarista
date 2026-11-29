using Microsoft.EntityFrameworkCore;
using Sugarista.Application.ContentPlanning;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;
using Xunit;

namespace Sugarista.Infrastructure.UnitTests;

public class ContentReminderEngineTests
{
    private static ApplicationDbContext CreateDesignTimeContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=sugarista_model_check;Username=postgres;Password=postgres")
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public void EfModel_ConfiguresAllContentPlanningEntitiesAndUniqueIndexes()
    {
        using var db = CreateDesignTimeContext();
        var model = db.Model;

        var occasionType = model.FindEntityType(typeof(Occasion));
        Assert.NotNull(occasionType);
        Assert.Contains(occasionType!.GetIndexes(), idx => idx.IsUnique && idx.Properties.Any(p => p.Name == nameof(Occasion.DedupeKey)));

        var reminderType = model.FindEntityType(typeof(ContentScheduledReminder));
        Assert.NotNull(reminderType);
        Assert.Contains(reminderType!.GetIndexes(), idx => idx.IsUnique && idx.Properties.Any(p => p.Name == nameof(ContentScheduledReminder.IdempotencyKey)));

        var categoryType = model.FindEntityType(typeof(OccasionCategory));
        Assert.NotNull(categoryType);
        Assert.Contains(categoryType!.GetIndexes(), idx => idx.IsUnique && idx.Properties.Any(p => p.Name == nameof(OccasionCategory.Slug)));

        var templateType = model.FindEntityType(typeof(ContentSmsTemplate));
        Assert.NotNull(templateType);
        Assert.Contains(templateType!.GetIndexes(), idx => idx.IsUnique && idx.Properties.Any(p => p.Name == nameof(ContentSmsTemplate.Code)));

        var contentType = model.FindEntityType(typeof(ContentTypeDefinition));
        Assert.NotNull(contentType);
        Assert.Contains(contentType!.GetIndexes(), idx => idx.IsUnique && idx.Properties.Any(p => p.Name == nameof(ContentTypeDefinition.Slug)));

        var adminUserType = model.FindEntityType(typeof(AdminUser));
        Assert.NotNull(adminUserType);
        var phoneProp = adminUserType!.FindProperty(nameof(AdminUser.PhoneNumber));
        Assert.NotNull(phoneProp);
        Assert.Equal(32, phoneProp!.GetMaxLength());
    }

    [Fact]
    public void AdminUser_SetPhoneNumber_TrimsAndHandlesEmptyAsNull()
    {
        var user = new AdminUser("editor", "ادیتور محتوا", "hash", "Admin");
        user.SetPhoneNumber("  09121234567  ");
        Assert.Equal("09121234567", user.PhoneNumber);

        user.SetPhoneNumber("   ");
        Assert.Null(user.PhoneNumber);
    }

    [Fact]
    public void ContentPlanningHelpers_HandlesLeapYearClampingAndMalformedJsonGracefully()
    {
        var tz = ContentPlanningHelpers.ResolveTimeZone("Asia/Tehran");
        // Non-leap Jalali year 1404 has 29 days in Esfand; day 30 should clamp safely without throwing
        var clamped = ContentPlanningHelpers.JalaliToUtc(1404, 12, 30, tz);
        var (y, m, d) = ContentPlanningHelpers.ToJalali(clamped, tz);
        Assert.Equal(1404, y);
        Assert.Equal(12, m);
        Assert.InRange(d, 29, 30);

        Assert.Empty(ContentPlanningHelpers.ParseGuidList("not-valid-json"));
        Assert.Empty(ContentPlanningHelpers.ParseStringList(""));
        Assert.Equal((10, 0), ContentPlanningHelpers.ParseTimeOfDay("invalid"));
        Assert.Equal((14, 30), ContentPlanningHelpers.ParseTimeOfDay("14:30"));
    }

    [Fact]
    public void ContentPlanningHelpers_CombineLocalDateAndTimeToUtc_RespectsTehranOffset()
    {
        var tz = ContentPlanningHelpers.ResolveTimeZone("Asia/Tehran");
        var baseUtc = ContentPlanningHelpers.JalaliToUtc(1405, 9, 27, tz, 9, 0);
        var combinedUtc = ContentPlanningHelpers.CombineLocalDateAndTimeToUtc(baseUtc, "10:30", tz);
        var local = TimeZoneInfo.ConvertTime(combinedUtc, tz);

        Assert.Equal(10, local.Hour);
        Assert.Equal(30, local.Minute);
    }
}
