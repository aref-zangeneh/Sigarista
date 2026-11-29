using Sugarista.Application.ContentPlanning;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Xunit;

namespace Sugarista.Application.UnitTests;

public class ContentPlanningTests
{
    private static readonly TimeZoneInfo TehranTz = ContentPlanningHelpers.ResolveTimeZone("Asia/Tehran");

    [Fact]
    public void JalaliConversion_RoundTripsYaldaDateAccurately()
    {
        var utc = ContentPlanningHelpers.JalaliToUtc(1405, 9, 30, TehranTz);
        var (y, m, d) = ContentPlanningHelpers.ToJalali(utc, TehranTz);

        Assert.Equal(1405, y);
        Assert.Equal(9, m);
        Assert.Equal(30, d);
        Assert.Equal("1405/09/30", ContentPlanningHelpers.FormatJalaliDate(utc, TehranTz));
    }

    [Fact]
    public void ResolveNextOccurrenceUtc_YearlyJalaliOccasion_RollsToNextYearAfterDatePasses()
    {
        var yalda = new Occasion
        {
            Title = "شب یلدا",
            StartDateUtc = ContentPlanningHelpers.JalaliToUtc(1404, 9, 30, TehranTz),
            CalendarSource = OccasionCalendarSource.Jalali,
            JalaliMonth = 9,
            JalaliDay = 30,
            IsRecurringYearly = true
        };

        var afterYalda = ContentPlanningHelpers.JalaliToUtc(1404, 10, 5, TehranTz);
        var next = ContentPlanningHelpers.ResolveNextOccurrenceUtc(yalda, afterYalda, TehranTz);
        var (ny, nm, nd) = ContentPlanningHelpers.ToJalali(next, TehranTz);

        Assert.Equal(1405, ny);
        Assert.Equal(9, nm);
        Assert.Equal(30, nd);
    }

    [Fact]
    public void ExpandOccurrencesInRange_RecurringOccasion_ReturnsMatchingYearInstances()
    {
        var nowruz = new Occasion
        {
            Title = "نوروز",
            StartDateUtc = ContentPlanningHelpers.JalaliToUtc(1403, 1, 1, TehranTz),
            CalendarSource = OccasionCalendarSource.Jalali,
            JalaliMonth = 1,
            JalaliDay = 1,
            IsRecurringYearly = true
        };

        var from = ContentPlanningHelpers.JalaliToUtc(1405, 1, 1, TehranTz).AddDays(-5);
        var to = ContentPlanningHelpers.JalaliToUtc(1406, 1, 10, TehranTz);
        var occurrences = ContentPlanningHelpers.ExpandOccurrencesInRange(nowruz, from, to, TehranTz);

        Assert.Equal(2, occurrences.Count);
        Assert.Contains(occurrences, o => ContentPlanningHelpers.FormatJalaliDate(o, TehranTz) == "1405/01/01");
        Assert.Contains(occurrences, o => ContentPlanningHelpers.FormatJalaliDate(o, TehranTz) == "1406/01/01");
    }

    [Fact]
    public void RenderSmsTemplate_ReplacesAllSupportedVariables()
    {
        var body = "یادآوری {CafeName}: {AssigneeName} عزیز، تا {OccasionTitle} ({EventDate}) فقط {DaysRemaining} روز باقی مانده. وظیفه: {TaskTitle} - {TaskDescription} | مهلت: {DueDate} | کمپین: {CampaignName}";
        var rendered = ContentPlanningHelpers.RenderSmsTemplate(body, new Dictionary<string, string?>
        {
            ["CafeName"] = "شوگاریستا",
            ["AssigneeName"] = "سارا",
            ["OccasionTitle"] = "شب یلدا",
            ["EventDate"] = "1405/09/30",
            ["DaysRemaining"] = "3",
            ["TaskTitle"] = "عکاسی دسر انار",
            ["TaskDescription"] = "نور گرم",
            ["DueDate"] = "1405/09/27",
            ["CampaignName"] = "کمپین یلدا"
        });

        Assert.Contains("شوگاریستا", rendered);
        Assert.Contains("سارا", rendered);
        Assert.Contains("شب یلدا", rendered);
        Assert.Contains("1405/09/30", rendered);
        Assert.Contains("3 روز", rendered);
        Assert.Contains("عکاسی دسر انار", rendered);
        Assert.Contains("کمپین یلدا", rendered);
        Assert.DoesNotContain("{", rendered);
    }

    [Fact]
    public void BuildOccasionDedupeKey_MatchesDuplicateTitleAndDate()
    {
        var dt = ContentPlanningHelpers.JalaliToUtc(1405, 9, 30, TehranTz);
        var k1 = ContentPlanningHelpers.BuildOccasionDedupeKey("  شب یلدا ", dt, true, OccasionCalendarSource.Jalali, 9, 30, TehranTz);
        var k2 = ContentPlanningHelpers.BuildOccasionDedupeKey("شب یلدا", dt.AddYears(1), true, OccasionCalendarSource.Jalali, 9, 30, TehranTz);

        Assert.Equal(k1, k2);
    }

    [Fact]
    public void AdminPermissions_ContentCalendarPermissionsAreRegisteredInCatalogAndAdminRole()
    {
        var keys = new[]
        {
            AdminPermissions.ContentCalendar.View,
            AdminPermissions.ContentCalendar.OccasionsCreate,
            AdminPermissions.ContentCalendar.OccasionsUpdate,
            AdminPermissions.ContentCalendar.OccasionsDelete,
            AdminPermissions.ContentCalendar.CampaignsManage,
            AdminPermissions.ContentCalendar.ContentCreate,
            AdminPermissions.ContentCalendar.ContentUpdate,
            AdminPermissions.ContentCalendar.ContentApprove,
            AdminPermissions.ContentCalendar.TasksManage,
            AdminPermissions.ContentCalendar.ReportsView,
            AdminPermissions.ContentCalendar.SettingsManage,
            AdminPermissions.ContentCalendar.SmsManage
        };

        foreach (var k in keys)
        {
            Assert.True(AdminPermissions.IsValid(k), $"Permission {k} should be valid");
            Assert.Contains(k, DefaultRolePermissions.Admin);
        }
    }
}
