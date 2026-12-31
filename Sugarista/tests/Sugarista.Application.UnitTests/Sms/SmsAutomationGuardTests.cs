using System.Text.Json;
using Sugarista.Application.Sms;

namespace Sugarista.Application.UnitTests.Sms;

public sealed class SmsAutomationGuardTests
{
    private sealed class InMemorySmsSettingsStore(SmsGlobalSettings settings) : ISmsSettingsStore
    {
        private SmsGlobalSettings _current = settings;
        public SmsGlobalSettings Get() => _current;
        public void Save(SmsGlobalSettings settings) => _current = settings.Clamp();
    }

    [Fact]
    public void Defaults_DisableEverySingleAutomaticSms()
    {
        var guard = new SmsAutomationGuard(new InMemorySmsSettingsStore(SmsGlobalSettings.Defaults));
        var policy = guard.GetPolicy();

        Assert.False(policy.MasterEnabled);
        Assert.Equal(0, policy.EnabledRuleCount());
        Assert.True(policy.RespectQuietHours);
        Assert.True(policy.RespectOptOuts);

        foreach (var key in Enum.GetValues<SmsAutomationKey>())
        {
            var decision = guard.Evaluate(key, ignoreQuietHours: true);
            Assert.False(decision.Allowed, $"Expected {key} to be OFF by default.");
            Assert.True(decision.BlockedByMaster);
        }
    }

    [Fact]
    public void LegacySettingsJson_WithoutAutomationsProperty_DeserializesToAllOff()
    {
        // Mirrors existing production app-setup.json prior to this deployment
        const string legacyJson = """
        {
          "maxRecipientsPerSend": 5000,
          "batchSize": 50,
          "maxRetries": 2,
          "retryDelaySeconds": 15,
          "dailyMessageLimit": 2000,
          "bulkEnabled": true,
          "failoverEnabled": false,
          "failoverProviderId": null,
          "historyRetentionDays": 90
        }
        """;

        var deserialized = JsonSerializer.Deserialize<SmsGlobalSettings>(
            legacyJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.Clamp();

        Assert.NotNull(deserialized.Automations);
        Assert.False(deserialized.EffectiveAutomations.MasterEnabled);
        Assert.Equal(0, deserialized.EffectiveAutomations.EnabledRuleCount());

        var guard = new SmsAutomationGuard(new InMemorySmsSettingsStore(deserialized));
        foreach (var key in Enum.GetValues<SmsAutomationKey>())
        {
            Assert.False(guard.IsAllowed(key, ignoreQuietHours: true));
        }
    }

    [Fact]
    public void MasterOff_BlocksEvenIfIndividualRuleIsOn()
    {
        var policy = SmsAutomationPolicy.AllOff with
        {
            MasterEnabled = false,
            CustomerWinBackEnabled = true,
            AbandonedCartEnabled = true,
            IncidentCriticalAlertEnabled = true
        };
        var guard = new SmsAutomationGuard(
            new InMemorySmsSettingsStore(SmsGlobalSettings.Defaults with { Automations = policy }));

        Assert.False(guard.IsAllowed(SmsAutomationKey.CustomerWinBack, ignoreQuietHours: true));
        Assert.False(guard.IsAllowed(SmsAutomationKey.AbandonedCart, ignoreQuietHours: true));
        Assert.False(guard.IsAllowed(SmsAutomationKey.IncidentCriticalAlert, ignoreQuietHours: true));
    }

    [Fact]
    public void MasterOn_AllowsOnlyExplicitlyEnabledRule_AndEnforcesQuietHours()
    {
        var policy = SmsAutomationPolicy.AllOff with
        {
            MasterEnabled = true,
            RespectQuietHours = true,
            QuietHoursStart = "22:00",
            QuietHoursEnd = "09:00",
            CustomerWinBackEnabled = true,
            IncidentCriticalAlertEnabled = true
        };
        var guard = new SmsAutomationGuard(
            new InMemorySmsSettingsStore(SmsGlobalSettings.Defaults with { Automations = policy }));

        // 14:00 Tehran = 10:30 UTC (daytime -> allowed)
        var tehranDaytimeUtc = new DateTimeOffset(2026, 12, 31, 10, 30, 0, TimeSpan.Zero);
        Assert.True(guard.IsAllowed(SmsAutomationKey.CustomerWinBack, utcNow: tehranDaytimeUtc));
        Assert.False(guard.IsAllowed(SmsAutomationKey.AbandonedCart, utcNow: tehranDaytimeUtc));

        // 23:30 Tehran = 20:00 UTC (quiet hours -> WinBack blocked, Critical Incident exempt)
        var tehranNightUtc = new DateTimeOffset(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
        var winBackNight = guard.Evaluate(SmsAutomationKey.CustomerWinBack, utcNow: tehranNightUtc);
        Assert.False(winBackNight.Allowed);
        Assert.True(winBackNight.BlockedByQuietHours);

        Assert.True(guard.IsAllowed(SmsAutomationKey.IncidentCriticalAlert, utcNow: tehranNightUtc));

        // 03:00 Tehran = 23:30 UTC (still inside overnight quiet window 22:00..09:00)
        var tehranEarlyMorningUtc = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero);
        Assert.True(SmsAutomationGuard.IsInQuietHours(policy, tehranEarlyMorningUtc));
        Assert.False(guard.IsAllowed(SmsAutomationKey.CustomerWinBack, utcNow: tehranEarlyMorningUtc));
    }

    [Fact]
    public void QuietHours_SameDayWindow_WorksAccurately()
    {
        var policy = SmsAutomationPolicy.AllOff with
        {
            MasterEnabled = true,
            RespectQuietHours = true,
            QuietHoursStart = "14:00",
            QuietHoursEnd = "16:30",
            AbandonedCartEnabled = true
        };

        // 15:00 Tehran = 11:30 UTC -> inside 14:00..16:30
        var insideUtc = new DateTimeOffset(2026, 12, 31, 11, 30, 0, TimeSpan.Zero);
        Assert.True(SmsAutomationGuard.IsInQuietHours(policy, insideUtc));

        // 17:00 Tehran = 13:30 UTC -> outside 14:00..16:30
        var outsideUtc = new DateTimeOffset(2026, 12, 31, 13, 30, 0, TimeSpan.Zero);
        Assert.False(SmsAutomationGuard.IsInQuietHours(policy, outsideUtc));
    }
}
