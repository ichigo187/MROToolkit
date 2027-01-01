using System;
using System.Collections.Generic;
using PawnIO;
using Xunit;

namespace MROToolkit.Tests;

public class IntelRegisterLimitsTests
{
    [Theory]
    [InlineData(0UL, 45UL)]
    [InlineData(3UL, 360UL)]
    [InlineData(5UL, 1440UL)]
    public void PowerLimitsUseTheProcessorsReportedRaplUnit(ulong unit, ulong encoded)
    {
        Assert.Equal(encoded, IntelMsrPowerLimit.EncodeWatts(45, unit));
        Assert.Equal(45, IntelMsrPowerLimit.DecodeWatts(encoded, unit));
    }

    [Fact]
    public void CeilingPreservesLowerOriginalTurboBins()
    {
        Assert.Equal(0x00282D3232UL, IntelRegisterLimits.BuildRatioCeiling(0x00282D363AUL, 50));
        Assert.Equal(0x00282D363AUL, IntelRegisterLimits.BuildRatioCeiling(0x00282D363AUL, 58));
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(0x0102030405060708UL)]
    [InlineData(0x300030UL)]
    public void UnknownRatioLayoutsAreRejected(ulong value)
    {
        Assert.Throws<NotSupportedException>(() => IntelRegisterLimits.RatioMask(value));
    }

    [Fact]
    public void RatioLimitCanBeRaisedBackToTheCapturedCeiling()
    {
        var registers = new Dictionary<uint, ulong> { [0xCE] = 1UL << 28, [0x1AD] = 0x282D363AUL };
        using var limits = new IntelRegisterLimits(address => registers[address], (address, value) => registers[address] = value, () => null);
        limits.Probe("intel-p-ratio", 0xB7, true);
        limits.Apply("intel-p-ratio", 50);
        var probe = limits.Probe("intel-p-ratio", 0xB7, true);
        Assert.Equal(58, probe.Maximum);
        Assert.Equal(50, probe.Current);
        limits.Apply("intel-p-ratio", 58);
        Assert.Equal(0x282D363AUL, registers[0x1AD]);
        Assert.False(limits.HasChanges);
    }

    [Fact]
    public void LockedRatioCapabilityDisablesTheControl()
    {
        var registers = new Dictionary<uint, ulong> { [0xCE] = 0, [0x1AD] = 0x3030 };
        using var limits = new IntelRegisterLimits(address => registers[address], (_, _) => throw new Exception("Unexpected write"), () => null);
        Assert.False(limits.Probe("intel-p-ratio", 0xB7, true).CanWrite);
        Assert.Throws<InvalidOperationException>(() => limits.Apply("intel-p-ratio", 40));
    }

    [Fact]
    public void ExternalChangesAreDetectedBeforeWriting()
    {
        var registers = new Dictionary<uint, ulong> { [0xCE] = 1UL << 28, [0x1AD] = 0x3030 };
        int writes = 0;
        using var limits = new IntelRegisterLimits(address => registers[address], (_, _) => writes++, () => null);
        limits.Probe("intel-p-ratio", 0xB7, true);
        registers[0x1AD] = 0x2828;
        var error = Assert.Throws<InvalidOperationException>(() => limits.Apply("intel-p-ratio", 40));
        Assert.True(error.Data.Contains("TuningConflict"));
        Assert.Equal(0, writes);
    }

    [Fact]
    public void UnexpectedReadbackPreservesTheOtherControllersValue()
    {
        var registers = new Dictionary<uint, ulong> { [0xCE] = 1UL << 28, [0x1AD] = 0x3030 };
        int writes = 0;
        using var limits = new IntelRegisterLimits(address => registers[address], (address, value) =>
        {
            writes++;
            registers[address] = writes == 1 ? 0x2929UL : value;
        }, () => null);
        limits.Probe("intel-p-ratio", 0xB7, true);
        var error = Assert.Throws<InvalidOperationException>(() => limits.Apply("intel-p-ratio", 40));
        Assert.True(error.Data.Contains("TuningConflict"));
        Assert.Equal(0x2929UL, registers[0x1AD]);
        Assert.True(limits.HasChanges);
        Assert.Equal(1, writes);
    }

    [Fact]
    public void WriteExceptionRestoresOnlyTheValueWrittenByThisOperation()
    {
        var registers = new Dictionary<uint, ulong> { [0xCE] = 1UL << 28, [0x1AD] = 0x3030 };
        int writes = 0;
        using var limits = new IntelRegisterLimits(address => registers[address], (address, value) =>
        {
            registers[address] = value;
            if (++writes == 1) throw new InvalidOperationException("Write transport failed");
        }, () => null);
        limits.Probe("intel-p-ratio", 0xB7, true);
        Assert.Throws<InvalidOperationException>(() => limits.Apply("intel-p-ratio", 40));
        Assert.Equal(0x3030UL, registers[0x1AD]);
        Assert.False(limits.HasChanges);
        Assert.Equal(2, writes);
    }

    [Fact]
    public void ReopeningControllerRetainsTheOriginalCeilingAndCanRestore()
    {
        var registers = new Dictionary<uint, ulong> { [0xCE] = 1UL << 28, [0x1AD] = 0x282D363A };
        var saved = new Dictionary<string, IntelRegisterLimits.RegisterState>();
        using (var first = new IntelRegisterLimits(address => registers[address], (address, value) => registers[address] = value,
            () => null, id => saved.GetValueOrDefault(id), (id, state) => saved[id] = state))
        {
            first.Probe("intel-p-ratio", 0xB7, true);
            first.Apply("intel-p-ratio", 50);
        }
        using var second = new IntelRegisterLimits(address => registers[address], (address, value) => registers[address] = value,
            () => null, id => saved.GetValueOrDefault(id), (id, state) => saved[id] = state);
        Assert.Equal(58, second.Probe("intel-p-ratio", 0xB7, true).Maximum);
        Assert.True(second.IsChanged("intel-p-ratio"));
        second.Restore("intel-p-ratio");
        Assert.Equal(0x282D363AUL, registers[0x1AD]);
        Assert.False(second.HasChanges);
    }

    [Fact]
    public void BaselinePersistenceFailurePreventsHardwareWrite()
    {
        var registers = new Dictionary<uint, ulong> { [0xCE] = 1UL << 28, [0x1AD] = 0x3030 };
        using var limits = new IntelRegisterLimits(address => registers[address], (_, _) => throw new Exception("Unexpected write"),
            () => null, saveBaseline: (_, _) => throw new InvalidOperationException("Disk full"));
        limits.Probe("intel-p-ratio", 0xB7, true);
        Assert.Throws<InvalidOperationException>(() => limits.Apply("intel-p-ratio", 40));
        Assert.Equal(0x3030UL, registers[0x1AD]);
    }

    [Fact]
    public void BatchSnapshotRestoresThePreviousCustomTable()
    {
        var registers = new Dictionary<uint, ulong> { [0xCE] = 1UL << 28, [0x1AD] = 0x282D363A };
        using var limits = new IntelRegisterLimits(address => registers[address], (address, value) => registers[address] = value, () => null);
        limits.Probe("intel-p-ratio", 0xB7, true);
        limits.Apply("intel-p-ratio", 50);
        ulong snapshot = limits.Capture("intel-p-ratio");
        limits.Apply("intel-p-ratio", 40);
        limits.RestoreSnapshot("intel-p-ratio", snapshot);
        Assert.Equal(0x282D3232UL, registers[0x1AD]);
        Assert.True(limits.HasChanges);
    }

    [Fact]
    public void RingLimitPreservesMinimumAndUnrelatedFields()
    {
        var registers = new Dictionary<uint, ulong> { [0x620] = 0xAB00142DUL };
        using var limits = new IntelRegisterLimits(address => registers[address], (address, value) => registers[address] = value, () => null);
        limits.Probe("intel-ring-ratio", 0xB7, true);
        limits.Apply("intel-ring-ratio", 40);
        Assert.Equal(0xAB001428UL, registers[0x620]);
        limits.Restore("intel-ring-ratio");
        Assert.Equal(0xAB00142DUL, registers[0x620]);
    }

    [Fact]
    public void ModernPlatformsDoNotUseTheLegacyCurrentRegister()
    {
        using var limits = new IntelRegisterLimits(_ => throw new Exception("Unexpected read"), (_, _) => throw new Exception("Unexpected write"), () => null);
        Assert.False(limits.Probe("intel-vr-current", 0xB7, true).CanWrite);
        Assert.False(limits.Probe("intel-e-ratio", 0xC6, true).CanWrite);
        Assert.False(limits.Probe("intel-e-ratio", 0xB7, false).CanWrite);
    }

    [Fact]
    public void LegacyCurrentLimitPreservesOtherFieldsAndRestoresTheOriginal()
    {
        var registers = new Dictionary<uint, ulong> { [0x601] = 0x1200000320UL };
        using var limits = new IntelRegisterLimits(address => registers[address], (address, value) => registers[address] = value, () => null);
        Assert.True(limits.Probe("intel-vr-current", 0x3C, false).CanWrite);
        limits.Apply("intel-vr-current", 80);
        Assert.Equal(0x1200000280UL, registers[0x601]);
        limits.Restore("intel-vr-current");
        Assert.Equal(0x1200000320UL, registers[0x601]);
    }
}
