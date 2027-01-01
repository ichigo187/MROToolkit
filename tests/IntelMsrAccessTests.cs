#nullable enable

using System;
using System.Threading;
using System.Runtime.ExceptionServices;
using PawnIO;
using Xunit;

namespace MROToolkit.Tests;

[CollectionDefinition("Intel MSR serialization", DisableParallelization = true)]
public class IntelMsrSerializationCollection { }

[Collection("Intel MSR serialization")]
public class IntelMsrAccessTests
{
    [Fact]
    public void TransactionIsReentrantAndReleasesAfterAnException()
    {
        Assert.Throws<InvalidOperationException>((Action)(() =>
        {
            using var outer = IntelMsrAccess.Enter();
            using var inner = IntelMsrAccess.Enter();
            throw new InvalidOperationException();
        }));
        Assert.True(OnOtherThread(() =>
        {
            using var transaction = IntelMsrAccess.TryEnter(0);
            return transaction != null;
        }));
    }

    [Fact]
    public void TransactionsUseTheSharedMsrMutexAcrossThreads()
    {
        using var gate = new Mutex(false, "Global\\Access_MSR");
        Assert.True(gate.WaitOne(1500));
        try
        {
            Assert.True(OnOtherThread(() =>
            {
                using var transaction = IntelMsrAccess.TryEnter(0);
                return transaction == null;
            }));
        }
        finally { gate.ReleaseMutex(); }
    }

    [Theory]
    [InlineData("power-read")]
    [InlineData("power-write")]
    [InlineData("temperature-read")]
    [InlineData("temperature-target")]
    [InlineData("temperature-offset")]
    public void PublicEntryPointsReturnBusyBeforeAccessingHardware(string operation)
    {
        using var transaction = IntelMsrAccess.Enter();
        var result = OnOtherThread(() =>
        {
            string detail;
            bool success = operation switch
            {
                "power-read" => IntelMsrPowerLimit.TryRead(out _, out _, out _, out detail),
                "power-write" => IntelMsrPowerLimit.TryApply(30, 45, out _, out detail),
                "temperature-read" => IntelMsrTemperatureLimit.TryRead(out _, out _, out _, out detail),
                "temperature-target" => IntelMsrTemperatureLimit.TryApplyTarget(80, out _, out _, out _, out detail),
                _ => IntelMsrTemperatureLimit.TryApplyOffset(20, out _, out _, out _, out detail)
            };
            return (success, detail);
        });
        Assert.False(result.success);
        Assert.Equal("MSR 通道忙，请稍后重试", result.detail);
    }

    private static T OnOtherThread<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception caught) { error = caught; }
        }) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "MSR lock operation did not finish.");
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
