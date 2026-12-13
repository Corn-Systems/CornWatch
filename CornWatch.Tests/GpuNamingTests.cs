using CornWatch.Core;

namespace CornWatch.Tests;

public class GpuNamingTests
{
    [Fact]
    public void AdapterLuidFormatsLikePerfCounterInstances()
    {
        var adapter = new DxgiAdapter("GPU", 0, 0x00014A30);
        Assert.Equal("luid_0x00000000_0x00014A30", adapter.LuidTag);
    }

    [Fact]
    public void AdapterLuidKeepsHighPart()
    {
        var adapter = new DxgiAdapter("GPU", 0, (0x12L << 32) | 0xABCDEF01);
        Assert.Equal("luid_0x00000012_0xABCDEF01", adapter.LuidTag);
    }

    [Theory]
    [InlineData("pid_10284_luid_0x00000000_0x00014A30_phys_0_eng_0_engtype_3D", "luid_0x00000000_0x00014A30")]
    [InlineData("luid_0x00000000_0x00016FF5_phys_0", "luid_0x00000000_0x00016FF5")]
    [InlineData("pid_1_engtype_3D", null)]
    [InlineData("luid_0x0000", null)]
    public void LuidTagIsExtractedFromInstanceNames(string instance, string? expected) =>
        Assert.Equal(expected, GpuMonitor.LuidTagOf(instance));

    [Theory]
    [InlineData("pid_10284_luid_0x00000000_0x00014A30_phys_0_eng_0_engtype_3D", "luid_0x00000000_0x00014A30_phys_0_eng_0")]
    [InlineData("pid_77_luid_0x00000000_0x00014A30_phys_0_eng_12_engtype_Compute", "luid_0x00000000_0x00014A30_phys_0_eng_12")]
    [InlineData("pid_1_engtype_3D", null)]
    [InlineData("luid_0x00000000_0x00014A30_phys_0", null)]
    public void EngineKeyIdentifiesThePhysicalEngine(string instance, string? expected) =>
        Assert.Equal(expected, GpuMonitor.EngineKeyOf(instance));

    [Fact]
    public void ProcessesOnTheSameEngineShareAKey() =>
        Assert.Equal(
            GpuMonitor.EngineKeyOf("pid_1_luid_0x00000000_0x00014A30_phys_0_eng_0_engtype_3D"),
            GpuMonitor.EngineKeyOf("pid_2_luid_0x00000000_0x00014A30_phys_0_eng_0_engtype_3D"));

    [Fact]
    public void AdapterChangeIsDetectedByLuid()
    {
        Assert.True(GpuMonitor.SameLuids(["luid_0x00000000_0x0001", "luid_0x00000000_0x0002"], ["LUID_0x00000000_0x0002", "luid_0x00000000_0x0001"]));
        Assert.False(GpuMonitor.SameLuids(["luid_0x00000000_0x0001"], ["luid_0x00000000_0x0003"]));
        Assert.False(GpuMonitor.SameLuids(["luid_0x00000000_0x0001"], []));
    }
}
