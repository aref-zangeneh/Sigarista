using Sugarista.Domain.Entities;

namespace Sugarista.Domain.UnitTests;

public class BaristaKpiTests
{
    [Fact]
    public void KpiRule_ShouldNormalizeScoreSignByType()
    {
        var penalty = KpiRule.Create("تأخیر در ورود", KpiRuleType.Penalty, KpiCategory.Discipline, 5, -150_000m);
        var reward = KpiRule.Create("مشتری‌مداری عالی", KpiRuleType.Reward, KpiCategory.Behavior, -8, -200_000m);

        Assert.Equal(-5, penalty.ScoreImpact);
        Assert.Equal(150_000m, penalty.AmountImpact);
        Assert.Equal(8, reward.ScoreImpact);
        Assert.Equal(200_000m, reward.AmountImpact);
    }

    [Fact]
    public void KpiSettings_ShouldProvideSaneDefaultsAndClampUpdates()
    {
        var settings = KpiSettings.CreateDefault();
        Assert.Equal(100, settings.BaseKpiScore);
        Assert.Equal(15m, settings.MaxPenaltyCapPercent);
        Assert.Equal(10, settings.GracePeriodMinutes);
        Assert.Equal(4m, settings.AllowedWastePercent);

        settings.Update(
            baseKpiScore: 100,
            kpiBonusPoolPercent: 20m,
            kpiBonusPoolFixedAmount: 5_000_000m,
            maxPenaltyCapPercent: 15m,
            gracePeriodMinutes: 7,
            allowedWastePercent: 3.5m,
            latePenaltyScore: 6,
            latePenaltyAmount: 100_000m,
            missedChecklistPenaltyScore: 4,
            lowWasteRewardScore: -5,
            highWastePenaltyScore: 10,
            monthlySalesTarget: 250_000_000m,
            salesExcessBonusPercent: 2.5m,
            upsellCommissionPercent: 4m,
            upsellCategoryIdsJson: "[]",
            notifyBaristaBySms: true);

        Assert.Equal(-6, settings.LatePenaltyScore);
        Assert.Equal(-4, settings.MissedChecklistPenaltyScore);
        Assert.Equal(5, settings.LowWasteRewardScore);
        Assert.Equal(-10, settings.HighWastePenaltyScore);
        Assert.True(settings.NotifyBaristaBySms);
    }

    [Fact]
    public void KpiLogEntry_RequireReasonAndSupportOverrideAudit()
    {
        Assert.ThrowsAny<ArgumentException>(() => KpiLogEntry.Create(
            Guid.NewGuid(), null, KpiRuleType.Penalty, KpiCategory.Quality,
            "تخطی از رسپی", 5, 0m, new DateOnly(2026, 12, 21),
            "   ", null, KpiLogSource.Manual, null, null, "ادمین"));

        var entry = KpiLogEntry.Create(
            Guid.NewGuid(), null, KpiRuleType.Penalty, KpiCategory.Quality,
            "تخطی از رسپی", 5, 50_000m, new DateOnly(2026, 12, 21),
            "عدم رعایت دوز اسپرسو در شیفت عصر", null, KpiLogSource.Manual, null, null, "ادمین کل");

        Assert.Equal(-5, entry.ScoreImpact);
        Assert.False(entry.IsOverridden);

        var now = DateTimeOffset.UtcNow;
        entry.Override("توضیحات باریستا پذیرفته شد", "مدیر ارشد", now);

        Assert.True(entry.IsOverridden);
        Assert.Equal("توضیحات باریستا پذیرفته شد", entry.OverrideReason);
        Assert.Equal("مدیر ارشد", entry.OverriddenByName);
        Assert.Equal(now.ToUniversalTime(), entry.OverriddenAtUtc);
    }
}
