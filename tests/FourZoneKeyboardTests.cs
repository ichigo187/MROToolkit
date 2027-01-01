using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using MROToolkit.Contracts;
using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public class FourZoneKeyboardTests
{
    private static LightChannelSettings Settings(string effect = "Single") =>
        new(effect, 3, 2, Color.White.ToArgb(), true, PowerExplicit: true);

    [Theory]
    [InlineData("Single", 1, 5)]
    [InlineData("Breathing", 2, 2)]
    [InlineData("Wave", 3, 8)]
    [InlineData("Rainbow", 5, 5)]
    [InlineData("Flash", 0x12, 8)]
    [InlineData("Mix", 0x13, 8)]
    public void EffectsSubmitColorsBeforeTheCommit(string effect, int code, int count)
    {
        Assert.True(FourZoneKeyboard.TryBuildReports(Settings(effect), true, 3, false, out var reports));
        Assert.Equal(count, reports.Count);
        Assert.All(reports, packet =>
        {
            Assert.Equal(9, packet.Length);
            Assert.Equal(0, packet[0]);
            Assert.Equal(0, packet[8]);
        });
        Assert.All(reports.SkipLast(1), packet => Assert.Equal(20, packet[1]));
        Assert.Equal(new byte[] { 0, 8, 2, (byte)code, (byte)(effect is "Single" or "Rainbow" ? 5 : 7), 36,
            (byte)(effect == "Breathing" ? 1 : 8), (byte)(effect == "Wave" ? 1 : 0), 0 }, reports[^1]);
    }

    [Fact]
    public void FourColorsKeepTheirZoneNumbers()
    {
        var settings = Settings() with { ZoneColors = [Color.Red.ToArgb(), Color.Lime.ToArgb(), Color.Blue.ToArgb(), Color.Black.ToArgb()] };
        Assert.True(FourZoneKeyboard.TryBuildReports(settings, true, 4, false, out var reports));
        Assert.Equal(new byte[] { 0, 20, 0, 1, 255, 0, 0, 0, 0 }, reports[3]);
        Assert.Equal(new byte[] { 0, 20, 0, 2, 0, 255, 0, 0, 0 }, reports[2]);
        Assert.Equal(new byte[] { 0, 20, 0, 3, 0, 0, 255, 0, 0 }, reports[1]);
        Assert.Equal(new byte[] { 0, 20, 0, 4, 0, 0, 0, 0, 0 }, reports[0]);
        Assert.Equal(4, FourZoneKeyboard.BuildGcuColor(settings)["ColorBlocks"]);
    }

    [Theory]
    [InlineData(false, 4, "Single")]
    [InlineData(true, 0, "Single")]
    [InlineData(true, 4, "Off")]
    public void OffSendsOnlyPowerCommands(bool on, int light, string effect)
    {
        Assert.True(FourZoneKeyboard.TryBuildReports(Settings(effect), on, light, false, out var reports));
        Assert.Equal(2, reports.Count);
        Assert.Equal(new byte[] { 0, 8, 1, 0, 0, 0, 0, 0, 0 }, reports[0]);
        Assert.Equal(new byte[] { 0, 8, 2, 255, 1, 50, 0, 0, 0 }, reports[1]);
    }

    [Fact]
    public void AFailedColorWritePreventsTheEffectCommit()
    {
        Assert.True(FourZoneKeyboard.TryBuildReports(Settings(), true, 4, false, out var reports));
        int writes = 0;
        Assert.False(FourZoneKeyboard.SendReports(reports, _ => ++writes < 2));
        Assert.Equal(2, writes);
    }

    [Fact]
    public void SingleColorHardwareDoesNotReceiveColorWritesOrAnimatedEffects()
    {
        Assert.True(FourZoneKeyboard.TryBuildReports(Settings(), true, 4, true, out var reports));
        Assert.Single(reports);
        Assert.Equal(new byte[] { 0, 8, 2, 1, 5, 50, 0, 0, 0 }, reports[0]);
        Assert.False(FourZoneKeyboard.TryBuildReports(Settings("Wave"), true, 4, true, out _));
        Assert.False(FourZoneKeyboard.TryBuildReports(Settings("unknown"), true, 4, false, out _));
    }

    [Fact]
    public void DeviceMatchingRejectsThePerKeyCollectionAndUnrelatedDevices()
    {
        Assert.True(FourZoneKeyboard.IsDevice(0x048D, 0xCE00, 0xFF12, 9));
        Assert.False(FourZoneKeyboard.IsDevice(0x048D, 0xCE00, 0xFF03, 9));
        Assert.False(FourZoneKeyboard.IsDevice(0x048D, 0x600B, 0xFF12, 9));
        Assert.False(FourZoneKeyboard.IsDevice(0x1234, 0xCE00, 0xFF12, 9));
        Assert.False(FourZoneKeyboard.IsDevice(0x048D, 0xCE00, 0xFF12, 8));
    }

    [Fact]
    public void PowerGatePreservesEveryOtherBit()
    {
        for (int value = 0; value <= 255; value++)
        {
            Assert.Equal(value & ~2, FourZoneKeyboard.PowerGateValue((byte)value, true));
            Assert.Equal(value | 2, FourZoneKeyboard.PowerGateValue((byte)value, false));
        }
    }

    [Fact]
    public void ZoneColorsAndDirectionSurviveSerializationAndLegacyFilesStillLoad()
    {
        var settings = Settings("Wave") with { ZoneColors = [1, 2, 3, 4], Direction = "RightLeft" };
        var serialize = typeof(LightingSettingsStore).GetMethod("Serialize", BindingFlags.Static | BindingFlags.NonPublic)!;
        string text = (string)serialize.Invoke(null, [settings])!;
        var restored = LightingSettingsStore.ParseLines(text.Split('\n'), "Single");
        Assert.Equal(settings.ZoneColors, restored.ZoneColors);
        Assert.Equal(settings.Direction, restored.Direction);
        Assert.True(restored.PowerOn);
        var legacy = LightingSettingsStore.ParseLines(["effect=Single", "color=-65536"], "Single");
        Assert.Null(legacy.ZoneColors);
        Assert.All(FourZoneKeyboard.ResolveColors(legacy), color => Assert.Equal(Color.Red.ToArgb(), color));
        var invalid = LightingSettingsStore.ParseLines(["zonecolors=1,broken,3,4"], "Single");
        Assert.Null(invalid.ZoneColors);
    }
}
