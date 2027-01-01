using System.Linq;
using MROToolkit.Gpu;
using Xunit;

namespace MROToolkit.Tests;

public class GpuVfSavedCurveTests
{
    private static NvapiVfPoint[] CurrentPoints() => Enumerable.Range(0, 8)
        .Select(index => new NvapiVfPoint(650 + index * 50, 1800 + index * 30, 30)).ToArray();

    [Fact]
    public void SavedOffsetsSurviveAChangedBaselineWithoutAccumulation()
    {
        var current = CurrentPoints();
        var saved = current.Select(point => point with { FrequencyMhz = 2400, DeltaMhz = 200 }).ToArray();
        Assert.True(NvapiVfCurve.TryPreparePoints(saved, current, false, out var result, out _));
        Assert.Equal(current[0], result[0]);
        for (int i = 1; i < current.Length; i++)
        {
            Assert.Equal(current[i].FrequencyMhz - current[i].DeltaMhz + 200, result[i].FrequencyMhz);
            Assert.Equal(200, result[i].DeltaMhz);
        }
        Assert.All(saved, point => Assert.Equal(200, point.DeltaMhz));
        Assert.True(NvapiVfCurve.TryPreparePoints(saved, result, false, out var reapplied, out _));
        Assert.Equal(result, reapplied);
    }

    [Fact]
    public void FullRangeStillPreservesTheReadOnlyFirstAnchor()
    {
        var current = CurrentPoints();
        var saved = current.Select(point => point with { FrequencyMhz = 2400, DeltaMhz = 200 }).ToArray();
        Assert.True(NvapiVfCurve.TryPreparePoints(saved, current, true, out var result, out _));
        Assert.Equal(current[0], result[0]);
        Assert.Equal(current[1].FrequencyMhz - current[1].DeltaMhz + 200, result[1].FrequencyMhz);
    }

    [Fact]
    public void ProtectedLowVoltagePointsUseTheCurrentCurve()
    {
        var current = CurrentPoints().Select(point => point with { VoltageMv = point.VoltageMv - 50 }).ToArray();
        var saved = current.Select(point => point with { FrequencyMhz = 2400, DeltaMhz = 200 }).ToArray();
        Assert.True(NvapiVfCurve.TryPreparePoints(saved, current, false, out var result, out _));
        Assert.Equal(current[1], result[1]);
        Assert.Equal(current[2].FrequencyMhz - current[2].DeltaMhz + 200, result[2].FrequencyMhz);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChangedVoltageLayoutIsRejectedBeforeWriting(bool fullRange)
    {
        var current = CurrentPoints();
        var saved = current.ToArray();
        saved[0] = saved[0] with { VoltageMv = 625 };
        Assert.False(NvapiVfCurve.TryPreparePoints(saved, current, fullRange, out var result, out _));
        Assert.Empty(result);
        Assert.False(NvapiVfCurve.TryPreparePoints(saved[..^1], current, fullRange, out _, out _));
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void InvalidSavedOffsetIsRejected(int offset)
    {
        var current = CurrentPoints();
        var saved = current.ToArray();
        saved[1] = saved[1] with { DeltaMhz = offset };
        Assert.False(NvapiVfCurve.TryPreparePoints(saved, current, false, out var result, out _));
        Assert.Empty(result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClearingGlobalCoreOffsetPreservesTheEditedCurveWithoutDoubleCounting(bool reflectedInPointDelta)
    {
        var clean = CurrentPoints();
        var before = clean.Select(point => point with
        {
            FrequencyMhz = point.FrequencyMhz + 100,
            DeltaMhz = point.DeltaMhz + (reflectedInPointDelta ? 100 : 0)
        }).ToArray();
        var edited = before.Select(point => point with
        {
            FrequencyMhz = point.FrequencyMhz + 45,
            DeltaMhz = point.DeltaMhz + 45
        }).ToArray();
        Assert.True(NvapiVfCurve.TryPreserveCurveAfterCoreReset(edited, before, clean, out var transferred, out _));
        Assert.True(NvapiVfCurve.TryPreparePoints(transferred, clean, true, out var result, out _));
        for (int i = 1; i < result.Length; i++)
        {
            Assert.Equal(clean[i].FrequencyMhz + 145, result[i].FrequencyMhz);
            Assert.Equal(clean[i].DeltaMhz + 145, result[i].DeltaMhz);
        }
    }

    [Fact]
    public void CoreOffsetTransferRejectsChangedVoltageAnchors()
    {
        var before = CurrentPoints();
        var after = before.ToArray();
        after[2] = after[2] with { VoltageMv = 751 };
        Assert.False(NvapiVfCurve.TryPreserveCurveAfterCoreReset(before, before, after, out var points, out _));
        Assert.Empty(points);
    }
}
