using CornWatch.Core;

namespace CornWatch.Tests;

public class ProcessGuardTests
{
    [Theory]
    [InlineData("chrome", true)]
    [InlineData("Code - Insiders", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(@"C:\Windows\notepad", false)]
    [InlineData("a/b", false)]
    [InlineData("name\u0000", false)]
    public void OnlyPlainProcessNamesAreAccepted(string name, bool expected) =>
        Assert.Equal(expected, ProcessActions.IsValidName(name));

    [Theory]
    [InlineData(0, false)]
    [InlineData(4, false)]
    [InlineData(-1, false)]
    [InlineData(1234, true)]
    public void SystemAndInvalidPidsAreRefused(int pid, bool expected) =>
        Assert.Equal(expected, ProcessActions.IsValidPid(pid));

    [Fact]
    public void CornWatchNeverEndsItself()
    {
        var message = ProcessActions.Kill(Environment.ProcessId, "testhost");
        Assert.Contains("can't end itself", message);
    }

    [Fact]
    public void KillRefusesWhenThePidNowBelongsToAnotherProgram()
    {
        using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 30 127.0.0.1 >nul")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        })!;
        try
        {
            var message = ProcessActions.Kill(child.Id, "notepad");
            Assert.Contains("already exited", message);
            Assert.False(child.HasExited);
        }
        finally { child.Kill(entireProcessTree: true); }
    }
}
