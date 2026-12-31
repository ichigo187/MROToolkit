using System.Reflection;
using MROToolkit.Hardware;
using MROToolkit.Mode;
using Xunit;

namespace MROToolkit.Tests;

public sealed class PerformanceModeReadbackTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(-2)]
    [InlineData(4)]
    [InlineData(255)]
    public void UnknownOperatingModeRemainsUnknown(int operatingMode)
    {
        Assert.Equal(-1, ConvertOperatingMode(operatingMode));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ReportedOperatingModePreservesExistingMapping(int operatingMode)
    {
        Assert.Equal(PowerModeMapping.ToVisualMode((ConsoleOperatingMode)operatingMode),
            ConvertOperatingMode(operatingMode));
    }

    private static int ConvertOperatingMode(int operatingMode) =>
        (int)typeof(MechrevoService).GetMethod("OpToMode", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { operatingMode })!;
}
