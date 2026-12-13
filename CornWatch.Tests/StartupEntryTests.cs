using CornWatch.Core;

namespace CornWatch.Tests;

public class StartupEntryTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\CornWatch\\CornWatch.exe\" --minimized", "C:\\Program Files\\CornWatch\\CornWatch.exe")]
    [InlineData("\"D:\\Tools\\CornWatch-Portable.exe\" --minimized", "D:\\Tools\\CornWatch-Portable.exe")]
    [InlineData("C:\\Tools\\CornWatch.exe --minimized", "C:\\Tools\\CornWatch.exe")]
    [InlineData("C:\\Tools\\CornWatch.exe", "C:\\Tools\\CornWatch.exe")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ExeIsReadFromTheRunValue(string? entry, string? expected) =>
        Assert.Equal(expected, StartupManager.ExeOf(entry));

    [Fact]
    public void EntryRoundTripsAnyExeName()
    {
        // 0.4.0 always wrote ...\CornWatch.exe, which doesn't exist for the portable build.
        const string portable = @"C:\Users\me\Downloads\CornWatch-Portable.exe";
        Assert.Equal(portable, StartupManager.ExeOf(StartupManager.EntryFor(portable)));
    }

    [Fact]
    public void PathsCompareCaseInsensitively()
    {
        Assert.True(StartupManager.SamePath(@"C:\Tools\CornWatch.exe", @"c:\tools\cornwatch.EXE"));
        Assert.False(StartupManager.SamePath(@"C:\Tools\CornWatch.exe", @"C:\Tools\CornWatch-Portable.exe"));
        Assert.False(StartupManager.SamePath(null, @"C:\Tools\CornWatch.exe"));
    }
}
