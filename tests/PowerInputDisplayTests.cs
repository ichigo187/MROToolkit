using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class PowerInputDisplayTests
{
    [Theory]
    [InlineData("GM5AR0A", "240")]
    [InlineData("GM6IR7D", "240")]
    [InlineData("GM7PQ8N", "240")]
    [InlineData("GM6IX8B", "240")]
    [InlineData("GM5HG0A", "240")]
    [InlineData("yilong15 Pro Series GM5HG0A", "240")]
    [InlineData("gm6ir7d", "240")]
    [InlineData("LAPKC71F", "230")]
    [InlineData("GM5TG0Y", "230")]
    [InlineData("GM55AR", "230")]
    [InlineData("GM5Q", "230")]
    [InlineData("GM55HG", "230")]
    [InlineData("WUJIE14-GX4HRXL", "230")]
    [InlineData("", "230")]
    [InlineData(null, "230")]
    public void Shared230WCodeUsesBoardFamilyForDisplay(string board, string expected)
    {
        Assert.True(PowerInputDecoder.TryDecodeAdapterWatts(0x08, out int watts));
        Assert.Equal(230, watts);
        Assert.Equal(expected, PowerInputDecoder.DisplayAdapterWatts(watts, board));
    }

    [Theory]
    [InlineData(180, "180")]
    [InlineData(210, "210")]
    [InlineData(240, "240")]
    [InlineData(250, "250")]
    [InlineData(280, "280")]
    [InlineData(330, "330")]
    public void OtherAdapterRatingsPreserveDisplay(int watts, string expected)
    {
        Assert.Equal(expected, PowerInputDecoder.DisplayAdapterWatts(watts, "GM5AR0A"));
    }
}
