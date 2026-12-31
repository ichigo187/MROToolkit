using System;
using System.Collections.Generic;
using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class FivePointFanTableTests
{
    private static readonly int[] Defaults = { 30, 45, 60, 75, 90 };
    private static readonly int[] Saved = { 25, 40, 65, 80, 100 };

    [Fact]
    public void LegacySixteenPointSavedCurveUsesExistingFivePointSampling()
    {
        int[] duties = { 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95 };
        Assert.Equal(new[] { 20, 40, 60, 75, 95 }, EcFanFivePointMaintenance.SavedTarget(duties, null));
        Assert.Equal(Saved, EcFanFivePointMaintenance.SavedTarget(Saved, null));
        Assert.Null(EcFanFivePointMaintenance.SavedTarget(new[] { 30, 45, 255, 75, 90 }, null));
    }

    [Fact]
    public void HealthyTableWithoutSavedCurveIsPreserved()
    {
        Assert.Null(EcFanFivePointMaintenance.ResolveTarget(Defaults, Array.Empty<int>(), null, false));
    }

    [Fact]
    public void EnabledSavedCurveTakesPriorityAndIsCopied()
    {
        int[] target = EcFanFivePointMaintenance.ResolveTarget(Defaults, Defaults, Saved, false)!;
        Assert.Equal(Saved, target);
        Assert.NotSame(Saved, target);
    }

    [Fact]
    public void CorruptedThirdPointUsesFirmwareDefaults()
    {
        Assert.Equal(Defaults, EcFanFivePointMaintenance.ResolveTarget(
            new[] { 30, 45, 255, 75, 90 }, Defaults, null, false));
    }

    [Fact]
    public void LeavingSavedCurveRestoresDefaultsEvenWhenCurrentTableIsValid()
    {
        Assert.Equal(Defaults, EcFanFivePointMaintenance.ResolveTarget(Saved, Defaults, null, true));
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(30, 80, 60, 75, 90)]
    [InlineData(30, 45, 255, 75, 90)]
    [InlineData(30, -1, 60, 75, 90)]
    public void InvalidFirmwareDefaultsUseFallback(int a, int b, int c, int d, int e)
    {
        Assert.Equal(Defaults, EcFanFivePointMaintenance.ResolveTarget(
            new[] { 255, 255, 255, 255, 255 }, new[] { a, b, c, d, e }, null, false));
    }

    [Fact]
    public void RawReadsPreserveInvalidBytesForRepairAndRollback()
    {
        Assert.True(EcFanFivePoint.TryReadRaw(0x743, _ => 255, out int[] values));
        Assert.All(values, value => Assert.Equal(255, value));
        Assert.False(EcFanFivePoint.IsValid(values));
    }

    [Fact]
    public void MatchingTableDoesNotWrite()
    {
        int writes = 0;
        bool ok = EcFanFivePoint.TrySetCore(Defaults, 0x743,
            address => (byte)Defaults[address - 0x743], (_, _) => { writes++; return true; }, out _);
        Assert.True(ok);
        Assert.Equal(0, writes);
    }

    [Fact]
    public void FailedInitialReadDoesNotWrite()
    {
        int writes = 0;
        Assert.False(EcFanFivePoint.TrySetCore(Saved, 0x743, _ => null,
            (_, _) => { writes++; return true; }, out _));
        Assert.Equal(0, writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartialFailureRestoresExactRawSnapshot(bool readbackFails)
    {
        byte[] memory = { 30, 45, 255, 75, 90 };
        byte[] before = (byte[])memory.Clone();
        int reads = 0;
        int writes = 0;
        var addresses = new List<int>();
        byte? Read(int address)
        {
            reads++;
            if (readbackFails && reads == 6) return null;
            return memory[address - 0x743];
        }
        bool Write(int address, byte value)
        {
            addresses.Add(address);
            writes++;
            if (!readbackFails && writes == 3) return false;
            memory[address - 0x743] = value;
            return true;
        }
        Assert.False(EcFanFivePoint.TrySetCore(Saved, 0x743, Read, Write, out string detail));
        Assert.Equal(before, memory);
        Assert.Contains("已还原原值", detail);
        Assert.All(addresses, address => Assert.InRange(address, 0x743, 0x747));
    }

    [Fact]
    public void ReadbackMismatchRestoresSnapshot()
    {
        byte[] memory = { 30, 45, 60, 75, 90 };
        byte[] before = (byte[])memory.Clone();
        int writes = 0;
        bool Write(int address, byte value)
        {
            writes++;
            if (writes != 3) memory[address - 0x743] = value;
            return true;
        }
        Assert.False(EcFanFivePoint.TrySetCore(Saved, 0x743,
            address => memory[address - 0x743], Write, out string detail));
        Assert.Equal(before, memory);
        Assert.Contains("回读不一致", detail);
    }
}
