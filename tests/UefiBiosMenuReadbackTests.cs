using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class UefiBiosMenuReadbackTests
{
    [Theory]
    [InlineData(0, 0, false, true)]
    [InlineData(0, 1, false, false)]
    [InlineData(1, 0, false, false)]
    [InlineData(1, 1, false, false)]
    [InlineData(1, 1, true, true)]
    [InlineData(1, 0, true, false)]
    [InlineData(0, 1, true, false)]
    public void BothSupportedMenusMustMatchRequestedState(byte cpu, byte memory, bool enable, bool expected)
    {
        byte[] data = new byte[112];
        data[0x6E] = data[0x60] = 1;
        data[0x6F] = cpu;
        data[0x33] = memory;
        Assert.Equal(expected, UefiBiosMenu.MatchesRequested(data, data.Length, true, true, enable));
    }

    [Fact]
    public void MemoryOnlyVariableCanUseShorterBuffer()
    {
        byte[] data = new byte[0x61];
        data[0x60] = data[0x33] = 1;
        Assert.True(UefiBiosMenu.MatchesRequested(data, data.Length, false, true, true));
        Assert.False(UefiBiosMenu.MatchesRequested(data, data.Length, true, true, true));
    }

    [Fact]
    public void MissingSupportOrTruncatedReadbackCannotConfirmSuccess()
    {
        byte[] data = new byte[112];
        data[0x6E] = 1;
        Assert.False(UefiBiosMenu.MatchesRequested(data, data.Length, true, true, false));
        Assert.False(UefiBiosMenu.MatchesRequested(data, 111, true, false, false));
        Assert.False(UefiBiosMenu.MatchesRequested(data, 113, true, false, false));
    }
}
