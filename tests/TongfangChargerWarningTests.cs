using System.Collections.Generic;
using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class TongfangChargerWarningTests
{
    [Theory]
    [InlineData(210, 0x80, 0, (int)ChargerWarning.PoorConnection)]
    [InlineData(210, 0x04, 0, (int)ChargerWarning.None)]
    [InlineData(199, 0x04, 0x02, (int)ChargerWarning.Uncertified)]
    [InlineData(199, 0x04, 0x04, (int)ChargerWarning.Uncertified)]
    [InlineData(199, 0x04, 0x06, (int)ChargerWarning.Uncertified)]
    [InlineData(199, 0x04, 0, (int)ChargerWarning.PowerOffOnly)]
    [InlineData(199, 0x04, 0x01, (int)ChargerWarning.PowerOffOnly)]
    [InlineData(199, 0x10, 0, (int)ChargerWarning.Unsupported)]
    [InlineData(199, 0x14, 0x02, (int)(ChargerWarning.Unsupported | ChargerWarning.Uncertified))]
    [InlineData(199, 0x14, 0, (int)(ChargerWarning.Unsupported | ChargerWarning.PowerOffOnly))]
    [InlineData(199, 0x80, 0, (int)ChargerWarning.None)]
    [InlineData(199, 0, 0, (int)ChargerWarning.None)]
    public void FirmwareFlagsSelectExpectedWarnings(int code, byte status, byte power, int expected)
    {
        var addresses = new List<int>();
        var monitor = new TongfangChargerWarningMonitor(address =>
        {
            addresses.Add(address);
            return address == 0x7A5 ? status : power;
        });
        Assert.Equal((ChargerWarning)expected, monitor.Process(code, true, true));
        Assert.Equal(code == 199 && (status & 0x04) != 0 ? new[] { 0x7A5, 0x7CC } : new[] { 0x7A5 }, addresses);
    }

    [Theory]
    [InlineData(false, true, 199)]
    [InlineData(true, false, 199)]
    [InlineData(false, false, 210)]
    [InlineData(true, true, 176)]
    public void OtherBackendsAndEventsDoNotReadHardware(bool tongfang, bool ecMode, int code)
    {
        int reads = 0;
        var monitor = new TongfangChargerWarningMonitor(_ => { reads++; return 0xFF; });
        Assert.Equal(ChargerWarning.None, monitor.Process(code, tongfang, ecMode));
        Assert.Equal(0, reads);
    }

    [Fact]
    public void FailedStatusReadDoesNotProduceWarning()
    {
        var monitor = new TongfangChargerWarningMonitor(_ => null);
        Assert.Equal(ChargerWarning.None, monitor.Process(199, true, true));
        Assert.Equal(ChargerWarning.None, monitor.Process(210, true, true));
    }

    [Fact]
    public void FailedPowerReadDoesNotReportPowerOffOnly()
    {
        var monitor = new TongfangChargerWarningMonitor(address => address == 0x7A5 ? (byte)0x04 : null);
        Assert.Equal(ChargerWarning.None, monitor.Process(199, true, true));
    }

    [Fact]
    public void IndependentUnsupportedFlagSurvivesFailedPowerRead()
    {
        var monitor = new TongfangChargerWarningMonitor(address => address == 0x7A5 ? (byte)0x14 : null);
        Assert.Equal(ChargerWarning.Unsupported, monitor.Process(199, true, true));
    }

    [Fact]
    public void RepeatedEventsAreDebouncedAndWarningsExpireIndependently()
    {
        long tick = 0;
        int reads = 0;
        var monitor = new TongfangChargerWarningMonitor(_ => { reads++; return 0x94; }, () => tick);
        Assert.Equal(ChargerWarning.Uncertified | ChargerWarning.Unsupported, monitor.Process(199, true, true));
        Assert.Equal(2, reads);
        tick = 500;
        Assert.Equal(ChargerWarning.None, monitor.Process(199, true, true));
        Assert.Equal(2, reads);
        Assert.Equal(ChargerWarning.PoorConnection, monitor.Process(210, true, true));
        tick = 1000;
        Assert.Equal(ChargerWarning.None, monitor.Process(199, true, true));
        tick = 30000;
        Assert.Equal(ChargerWarning.Uncertified | ChargerWarning.Unsupported, monitor.Process(199, true, true));
        Assert.Equal(ChargerWarning.None, monitor.Process(210, true, true));
    }
}
