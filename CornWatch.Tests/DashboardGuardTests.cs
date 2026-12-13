using CornWatch.UI.Dashboard;

namespace CornWatch.Tests;

public class DashboardGuardTests
{
    private const string Dashboard = @"C:\Users\Corn Fan\AppData\Local\CornSystems\CornWatch\UI\Dashboard.html";

    [Theory]
    [InlineData("file:///C:/Users/Corn%20Fan/AppData/Local/CornSystems/CornWatch/UI/Dashboard.html", true)]
    [InlineData("file:///c:/users/corn%20fan/appdata/local/cornsystems/cornwatch/ui/dashboard.html#top", true)]
    [InlineData("file:///C:/Users/Corn%20Fan/Downloads/evil.html", false)]
    [InlineData("https://example.com/", false)]
    [InlineData("about:blank", false)]
    [InlineData("", false)]
    public void OnlyTheDashboardMayLoad(string uri, bool expected) =>
        Assert.Equal(expected, MainForm.IsDashboard(uri, Dashboard));
}
