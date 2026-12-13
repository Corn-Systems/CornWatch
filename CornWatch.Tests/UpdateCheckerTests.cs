namespace CornWatch.Tests;

public class UpdateCheckerTests
{
    [Theory]
    [InlineData("v0.3.0", "0.2.0", true)]
    [InlineData("0.3.0", "0.2.0", true)]
    [InlineData("V1.0", "0.9.9", true)]
    [InlineData("v0.10.0", "0.9.0", true)]      // numeric, not string, comparison
    [InlineData("v0.2.0", "0.2.0", false)]
    [InlineData("v0.1.0", "0.2.0", false)]
    [InlineData("v0.3.0-beta", "0.3.0", false)] // suffix ignored
    [InlineData("v0.3.0+abc123", "0.2.0", true)]
    [InlineData("2", "1.5.0", true)]
    [InlineData("nightly", "0.2.0", false)]     // unparseable tags never count as newer
    [InlineData("", "0.2.0", false)]
    public void IsNewerComparesVersions(string remoteTag, string local, bool expected) =>
        Assert.Equal(expected, UpdateChecker.IsNewer(remoteTag, local));

    [Theory]
    [InlineData("v1.0.0", "1.0.0-rc.1", true)]   // testers on the RC hear about the release
    [InlineData("v1.0.0-rc.2", "1.0.0-rc.1", true)]
    [InlineData("v1.0.0-rc.10", "1.0.0-rc.9", true)] // numeric, not text, comparison
    [InlineData("v1.0.0-rc.1", "1.0.0-rc.1", false)]
    [InlineData("v1.0.0-rc.1", "1.0.0", false)]
    [InlineData("v1.0.0-beta", "1.0.0-alpha", true)]
    [InlineData("v1.0.1-rc.1", "1.0.0", true)]
    public void PreReleasesCompareLikeSemVer(string remoteTag, string local, bool expected) =>
        Assert.Equal(expected, UpdateChecker.IsNewer(remoteTag, local));
}
