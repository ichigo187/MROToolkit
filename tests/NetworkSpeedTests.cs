using MROToolkit.Monitoring;
using Xunit;

namespace MROToolkit.Tests;

public sealed class NetworkSpeedTests
{
    [Fact]
    public void RatesUseActualElapsedTimeAndOnlyCounterDifferences()
    {
        var statistics = new NetworkSpeedStatistics();
        Assert.Null(statistics.Update("wifi", "Wi-Fi", 10000, 20000, 1000).Download);
        var sample = statistics.Update("wifi", "Wi-Fi", 14096, 21024, 3000);
        Assert.Equal(2048d, sample.Download);
        Assert.Equal(512d, sample.Upload);
        sample = statistics.Update("wifi", "Wi-Fi", 14096, 21024, 4000);
        Assert.Equal(0d, sample.Download);
        Assert.Equal(0d, sample.Upload);
    }

    [Fact]
    public void AdapterChangesDisconnectsCounterResetsAndResumeRequireNewBaseline()
    {
        var statistics = new NetworkSpeedStatistics();
        statistics.Update("wifi", "Wi-Fi", 10000, 20000, 1000);
        Assert.Null(statistics.Update("ethernet", "Ethernet", 50000, 60000, 2000).Download);
        Assert.Null(statistics.Update("ethernet", "Ethernet", 1, 1, 3000).Upload);
        Assert.Null(statistics.Update("", "", 0, 0, 4000).Download);
        Assert.Null(statistics.Update("ethernet", "Ethernet", 100, 100, 5000).Download);
        Assert.Null(statistics.Update("ethernet", "Ethernet", 10000, 10000, 40000).Download);
        statistics.Reset();
        Assert.Null(statistics.Update("ethernet", "Ethernet", 20000, 20000, 41000).Download);
    }
}
