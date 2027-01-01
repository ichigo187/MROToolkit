using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class GcuControlReadinessTests
{
    [Fact]
    public void ConnectedBridgeNeedsOneMinuteWithoutControlState()
    {
        var readiness = new GcuControlReadiness();
        Assert.False(readiness.Observe(true, false, 1000));
        Assert.False(readiness.Observe(true, false, 60999));
        Assert.True(readiness.Observe(true, false, 61000));
        Assert.True(readiness.Observe(true, false, 90000));
    }

    [Fact]
    public void ReportedModeClearsFailureAndRestartsWaiting()
    {
        var readiness = new GcuControlReadiness();
        readiness.Observe(true, false, 0);
        Assert.True(readiness.Observe(true, false, 60000));
        Assert.False(readiness.Observe(true, true, 60001));
        Assert.False(readiness.Observe(true, false, 90000));
        Assert.False(readiness.Observe(true, false, 149999));
        Assert.True(readiness.Observe(true, false, 150000));
    }

    [Fact]
    public void OfflineOrLocalBackendResetsWaiting()
    {
        var readiness = new GcuControlReadiness();
        readiness.Observe(true, false, 0);
        Assert.False(readiness.Observe(false, false, 60000));
        Assert.False(readiness.Observe(true, false, 120000));
        Assert.True(readiness.Observe(true, false, 180000));
    }
}
