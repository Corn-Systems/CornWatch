using System.Text.Json;
using CornWatch.Core;

namespace CornWatch.Tests;

public class PrivacyPolicyTests
{
    [Fact]
    public void FreshSettingsAskFirstWithBothOnlineFeaturesOff()
    {
        var settings = new AppSettings();
        Assert.True(settings.NeedsWelcome);
        Assert.False(settings.CheckForUpdates);
        Assert.False(settings.DiscordRichPresence);
    }

    [Fact]
    public void UpdateCheckSavedBeforeThePolicyExistedIsNotConsent()
    {
        var settings = new AppSettings { CheckForUpdates = true, PrivacyPolicyVersion = 0 };
        settings.Normalize();
        Assert.False(settings.CheckForUpdates);
    }

    [Fact]
    public void AcceptedChoicesSurvive()
    {
        var settings = new AppSettings { CheckForUpdates = true, DiscordRichPresence = true, PrivacyPolicyVersion = privacyPolicy.version };
        settings.Normalize();
        Assert.False(settings.NeedsWelcome);
        Assert.True(settings.CheckForUpdates);
        Assert.True(settings.DiscordRichPresence);
    }

    [Fact]
    public void OlderPolicyAsksAgainButKeepsTheChoices()
    {
        var settings = new AppSettings { CheckForUpdates = true, PrivacyPolicyVersion = privacyPolicy.version - 1 };
        settings.Normalize();
        Assert.True(settings.NeedsWelcome);
        Assert.True(settings.CheckForUpdates);
    }

    [Fact]
    public void NeedsWelcomeIsNotWrittenToTheSettingsFile() =>
        Assert.DoesNotContain("needsWelcome", JsonSerializer.Serialize(new AppSettings()), StringComparison.OrdinalIgnoreCase);
}
