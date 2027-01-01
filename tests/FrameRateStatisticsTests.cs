using System;
using System.Globalization;
using System.Linq;
using MROToolkit.Monitoring;
using Xunit;

namespace MROToolkit.Tests;

public sealed class FrameRateStatisticsTests
{
    private static FrameRateStatistics Create()
    {
        var statistics = new FrameRateStatistics();
        statistics.SetTarget(42, "game");
        statistics.Accept("Application,ProcessID,SwapChainAddress,TimeInSeconds,msBetweenPresents", 0);
        return statistics;
    }

    private static void Add(FrameRateStatistics statistics, int count, double ms, string chain = "0x1", int pid = 42)
    {
        for (int index = 0; index < count; index++)
            statistics.Accept(string.Create(CultureInfo.InvariantCulture, $"game.exe,{pid},{chain},{index * ms / 1000:F8},{ms:F8}"), index);
    }

    [Fact]
    public void StableFramesProvideFpsLowAndMedianWithoutSummingSwapChains()
    {
        var statistics = Create();
        Add(statistics, 600, 1000d / 60);
        Add(statistics, 300, 1000d / 30, "0x2");
        var snapshot = statistics.Read(1000);
        Assert.Equal(60, snapshot.Fps.Value, 3);
        Assert.Equal(60, snapshot.LowFps.Value, 3);
        Assert.Equal(1000d / 60, snapshot.FrameTimeMs.Value, 3);
    }

    [Fact]
    public void LowFpsUsesAverageOfSlowestOnePercentOfFrameTimes()
    {
        var statistics = Create();
        double time = 0;
        for (int index = 0; index < 200; index++)
        {
            double ms = index < 2 ? 100 : 10;
            time += ms / 1000;
            statistics.Accept(string.Create(CultureInfo.InvariantCulture, $"game.exe,42,0x1,{time:F8},{ms}"), index);
        }
        Assert.Equal(10, statistics.Read(500).LowFps);
    }

    [Fact]
    public void StaleDataAndTargetChangesNeverReusePreviousFps()
    {
        var statistics = Create();
        Add(statistics, 120, 1000d / 60);
        Assert.NotNull(statistics.Read(500).Fps);
        Assert.Null(statistics.Read(3000).Fps);
        statistics.SetTarget(99, "another");
        Assert.Null(statistics.Read(500).Fps);
        Add(statistics, 120, 1000d / 60);
        Assert.Null(statistics.Read(500).Fps);
    }

    [Fact]
    public void MissingIntervalsUseTimestampDifferencesAndHeaderOrderCanChange()
    {
        var statistics = new FrameRateStatistics();
        statistics.SetTarget(42, "game,dx12");
        statistics.Accept("TimeInSeconds,Application,ProcessID,SwapChainAddress", 0);
        for (int index = 0; index < 120; index++)
            statistics.Accept(string.Create(CultureInfo.InvariantCulture, $"{index / 60d:F8},\"game,dx12.exe\",42,0x1"), index);
        Assert.Equal(60, statistics.Read(500).Fps.Value, 3);
    }

    [Fact]
    public void SmallSamplesDoNotInventOnePercentLow()
    {
        var statistics = Create();
        Add(statistics, 50, 1000d / 60);
        Assert.NotNull(statistics.Read(500).Fps);
        Assert.Null(statistics.Read(500).LowFps);
    }

    [Fact]
    public void GroupsCoverEachMetricOnceWithoutMixingMemoryWithProcessorRows()
    {
        int[] items = OverlayLayout.DefaultGroups.SelectMany(OverlayLayout.Items).ToArray();
        Assert.Equal(22, items.Length);
        Assert.Equal(items.Length, items.Distinct().Count());
        Assert.DoesNotContain(64, OverlayLayout.Items("cpu"));
        Assert.DoesNotContain(8192, OverlayLayout.Items("gpu"));
        Assert.Equal(new[] { 64 }, OverlayLayout.Items("ram"));
        Assert.Equal(new[] { 8192 }, OverlayLayout.Items("vram"));
    }

    [Fact]
    public void SavedGroupOrderDropsUnknownDuplicatesAndAppendsMissingGroups()
    {
        string[] order = OverlayLayout.NormalizeGroups("cpu,cpu,unknown,fps");
        Assert.Equal("cpu", order[0]);
        Assert.Equal("fps", order[1]);
        Assert.Equal(OverlayLayout.DefaultGroups.Length, order.Distinct().Count());
        Assert.Equal(OverlayLayout.DefaultGroups.Order(), order.Order());
    }

    private static FrameRateStatistics CreateModern()
    {
        var statistics = new FrameRateStatistics();
        statistics.SetTarget(42, "game");
        statistics.Accept("Application,ProcessID,SwapChainAddress,CPUStartTime,FrameTime,DisplayLatency,DisplayedTime,FrameType", 0);
        return statistics;
    }

    private static void AddModern(FrameRateStatistics statistics, int index, string displayMs = "8.333333333",
        string frameType = "Application", double latency = 20, string chain = "0x1") =>
        statistics.Accept(string.Create(CultureInfo.InvariantCulture,
            $"game.exe,42,{chain},{index * 1000d / 60:F8},16.666666667,{latency:F8},{displayMs},{frameType}"), index);

    [Theory]
    [InlineData("Intel XeSS-FG")]
    [InlineData("AMD AFMF")]
    [InlineData("Unknown")]
    public void DisplayFpsIncludesGeneratedFramesSharingApplicationTimestamp(string generatedType)
    {
        var statistics = CreateModern();
        for (int index = 0; index < 180; index++)
        {
            AddModern(statistics, index);
            AddModern(statistics, index, frameType: generatedType, latency: 20 + 1000d / 120);
        }
        FrameRateSnapshot snapshot = statistics.Read(500);
        Assert.Equal(60, snapshot.Fps.Value, 3);
        Assert.Equal(60, snapshot.LowFps.Value, 3);
        Assert.Equal(120, snapshot.DisplayFps.Value, 3);
        Assert.Equal(1000d / 60, snapshot.FrameTimeMs.Value, 3);
        Assert.Null(statistics.Read(3000).DisplayFps);
        statistics.SetTarget(99, "another");
        Assert.Null(statistics.Read(500).DisplayFps);
    }

    [Theory]
    [InlineData("NA")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void MissingDisplayDataDoesNotSubstituteApplicationFps(string displayedMs)
    {
        var statistics = CreateModern();
        for (int index = 0; index < 120; index++) AddModern(statistics, index, displayedMs);
        var snapshot = statistics.Read(500);
        Assert.Equal(60, snapshot.Fps.Value, 3);
        Assert.Null(snapshot.DisplayFps);
    }

    [Fact]
    public void DisplaySamplesExpireWhileApplicationContinuesPresenting()
    {
        var statistics = CreateModern();
        for (int index = 0; index < 120; index++) AddModern(statistics, index, "16.666666667");
        Assert.Equal(60, statistics.Read(500).DisplayFps.Value, 3);
        for (int index = 120; index < 3000; index++) AddModern(statistics, index, "NA");
        Assert.NotNull(statistics.Read(3000).Fps);
        Assert.Null(statistics.Read(3000).DisplayFps);
    }

    [Fact]
    public void DisplayFpsUsesSameSwapChainAndDeduplicatesDisplayTimes()
    {
        var statistics = CreateModern();
        for (int index = 0; index < 180; index++)
        {
            AddModern(statistics, index, "16.666666667");
            AddModern(statistics, index, "16.666666667");
        }
        for (int index = 0; index < 20; index++)
            AddModern(statistics, index, "8.333333333", chain: "0x2");
        Assert.Equal(60, statistics.Read(500).DisplayFps.Value, 3);
    }

    [Fact]
    public void LegacyCsvLeavesDisplayFpsUnavailable()
    {
        var statistics = Create();
        Add(statistics, 120, 1000d / 60);
        Assert.Equal(60, statistics.Read(500).Fps.Value, 3);
        Assert.Null(statistics.Read(500).DisplayFps);
    }
}
