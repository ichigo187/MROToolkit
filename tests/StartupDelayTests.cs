using System;
using Xunit;

namespace MROToolkit.Tests;

public sealed class StartupDelayTests
{
    [Theory]
    [InlineData(0, true)]
    [InlineData(10, false)]
    [InlineData(30, false)]
    public void ExistingDelayedTriggersRequireTaskRepair(int delaySeconds, bool expected)
    {
        Assert.Equal(TimeSpan.Zero, Startup.GetUserStartupTaskPlan().TriggerDelay);
        Assert.Equal(expected, Startup.MatchesStartupTriggerDelay(TimeSpan.FromSeconds(delaySeconds)));
    }
}
