using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class BaolongdaTemperatureLimitTests
{
    [Theory]
    [InlineData(true, false, 60, 105, true)]
    [InlineData(true, false, -1, -1, false)]
    [InlineData(true, false, 60, 60, false)]
    [InlineData(false, false, 60, 105, false)]
    [InlineData(false, true, 60, 105, true)]
    [InlineData(false, true, -1, -1, false)]
    public void LocalBackendRangeEnablesTemperatureLimitWithoutGcuStatus(
        bool baolongda, bool statusSeen, int minimum, int maximum, bool expected)
    {
        // 绕过硬件对象构造，仅验证已有后端与范围的能力判断。
        var hw = (MechrevoHw)RuntimeHelpers.GetUninitializedObject(typeof(MechrevoHw));
        GC.SuppressFinalize(hw);
        if (baolongda)
        {
            var backend = (BaolongdaBackend)RuntimeHelpers.GetUninitializedObject(typeof(BaolongdaBackend));
            typeof(MechrevoHw).GetField("_baolongda", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(hw, backend);
        }
        SetProperty(hw, nameof(MechrevoHw.TccStatusSeen), statusSeen);
        SetProperty(hw, nameof(MechrevoHw.TccMinimum), minimum);
        SetProperty(hw, nameof(MechrevoHw.TccMaximum), maximum);

        Assert.False(hw.IsGcuConnected);
        Assert.Equal(expected, hw.TccAdjustable);
        Assert.Equal(statusSeen, hw.TccStatusSeen);
    }

    private static void SetProperty(MechrevoHw hw, string name, object value) =>
        typeof(MechrevoHw).GetProperty(name, BindingFlags.Instance | BindingFlags.Public)!.SetValue(hw, value);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void NonTongfangGcuConnectionCannotReplaceTemperatureLimitEvidence(bool statusSeen, bool expected)
    {
        var hw = (MechrevoHw)RuntimeHelpers.GetUninitializedObject(typeof(MechrevoHw));
        GC.SuppressFinalize(hw);
        Func<string, object, Task> publish = (_, _) => Task.CompletedTask;
        typeof(MechrevoHw).GetField("_publishOverride", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(hw, publish);
        SetProperty(hw, nameof(MechrevoHw.AmdPlatformReported), false);
        SetProperty(hw, nameof(MechrevoHw.TccStatusSeen), statusSeen);
        SetProperty(hw, nameof(MechrevoHw.TccMinimum), 60);
        SetProperty(hw, nameof(MechrevoHw.TccMaximum), 105);

        Assert.False(hw.IsTongfangFamily);
        Assert.True(hw.IsGcuConnected);
        Assert.Equal(expected, hw.TccAdjustable);
    }
}
