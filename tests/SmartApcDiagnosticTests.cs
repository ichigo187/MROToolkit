using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class SmartApcDiagnosticTests
{
    [Theory]
    [InlineData(0xA0, 15, 0xA3, 255)]
    [InlineData(0xA7, 0, 0xA5, 0)]
    public void DbOnlyTargetPreservesCtgpOffsetAndControlBits(int control, int db, int expectedControl, int expectedFlag)
    {
        var caps = new EcGpuPower.Capabilities { FloorWatts = 115, BaseMaxWatts = 145, DbMaxWatts = 25 };
        byte[] old = [(byte)control, 23, 0, 10];
        byte[] target = EcGpuPower.CreateSmartApcTarget(caps, 145, db, old, applyCtgp: false);

        Assert.Equal((byte)expectedControl, target[0]);
        Assert.Equal((byte)23, target[1]);
        Assert.Equal((byte)expectedFlag, target[2]);
        Assert.Equal((byte)db, target[3]);
        Assert.Equal((byte)control, old[0]);
    }

    [Fact]
    public void CtgpCapableTargetStillAppliesCtgpAndDb()
    {
        var caps = new EcGpuPower.Capabilities { FloorWatts = 115, BaseMaxWatts = 145, DbMaxWatts = 25 };
        byte[] target = EcGpuPower.CreateSmartApcTarget(caps, 135, 15, [0xA0, 0, 0, 0], applyCtgp: true);
        Assert.Equal(new byte[] { 0xA7, 20, 255, 15 }, target);
    }

    [Fact]
    public void CompleteTableShowsRawValuesAndRangeArithmetic()
    {
        byte[] table = [0, 0, 1, 0, 30, 25, 0, 115, 0, 0, 0, 0];
        string report = EcGpuPower.FormatSmartApcDiagnostic(table, 12, true, "", null);

        Assert.Contains("[07]=0x73 (115)", report);
        Assert.Contains("cTGP 115–145 W", report);
        Assert.Contains("DB 0–25 W", report);
        Assert.Contains("联动总功耗 115–170 W", report);
        Assert.Contains("当前能力缓存=未建立", report);
    }

    [Fact]
    public void PartialReadDoesNotParseUnreadBytesAsZero()
    {
        byte[] table = [1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        string report = EcGpuPower.FormatSmartApcDiagnostic(table, 3, false, "索引 3 读取失败，Win32=5", null);

        Assert.Contains("有效字节=3/12", report);
        Assert.Contains("[02]=0x03 (3)", report);
        Assert.DoesNotContain("[03]=", report);
        Assert.Contains("Win32=5", report);
        Assert.Contains("本次表解析=无有效范围", report);
    }

    [Fact]
    public void InvalidTableKeepsCachedRangeVisible()
    {
        byte[] table = [0, 0, 255, 0, 0, 0, 0, 115, 0, 0, 0, 0];
        var cached = new EcGpuPower.Capabilities { FloorWatts = 115, BaseMaxWatts = 145, DbMaxWatts = 25 };
        string report = EcGpuPower.FormatSmartApcDiagnostic(table, 12, true, "", cached);

        Assert.Contains("[02]=0xFF (255)", report);
        Assert.Contains("本次表解析=无有效范围", report);
        Assert.Contains("当前能力缓存=cTGP 115–145 W", report);
    }
}
