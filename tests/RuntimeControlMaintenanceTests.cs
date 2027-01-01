using System;
using System.Collections.Generic;
using System.Threading;
using MROToolkit.Hardware;
using MROToolkit.Mode;
using Xunit;

namespace MROToolkit.Tests;

public sealed class RuntimeControlMaintenanceTests
{
    [Theory]
    [InlineData(true, false, -1, true)]
    [InlineData(true, true, 3, true)]
    [InlineData(true, true, 0, false)]
    [InlineData(true, true, 1, false)]
    [InlineData(true, true, 2, false)]
    [InlineData(false, false, -1, false)]
    public void ReadSuspensionPreservesActiveStateUntilConfirmedExit(bool active, bool pending, int expected, bool suspend)
    {
        var protection = new CustomModeProtection();
        protection.SetActive(active);
        Assert.Equal(suspend, CustomModeProtection.ShouldSuspend(protection.Active, pending, expected));
        Assert.Equal(active, protection.Active);
        protection.SetActive(false);
        Assert.False(protection.Active);
    }

    [Theory]
    [InlineData(ConsoleOperatingMode.Gaming, 0)]
    [InlineData(ConsoleOperatingMode.Turbo, 1)]
    [InlineData(ConsoleOperatingMode.Office, 2)]
    public void ConfirmedBuiltInReadbackIsVisibleWhileCustomProtectionIsStillActive(ConsoleOperatingMode mode, int visualMode)
    {
        var protection = new CustomModeProtection();
        protection.SetActive(true);
        bool suspend = CustomModeProtection.ShouldSuspend(protection.Active, true, (int)mode);
        Assert.False(suspend);
        Assert.Equal(visualMode, MechrevoService.ResolveCurrentMode(suspend, (int)mode));
        Assert.True(protection.Active);
        Assert.Equal(3, MechrevoService.ResolveCurrentMode(
            CustomModeProtection.ShouldSuspend(protection.Active, false, -1), (int)mode));
    }

    [Theory]
    [InlineData(true, true, false, false, true)]
    [InlineData(false, true, false, false, false)]
    [InlineData(true, false, false, false, false)]
    [InlineData(true, true, true, false, false)]
    [InlineData(true, true, false, true, false)]
    public void EcMaintenanceRequiresTongfangEcWritableSession(bool tongfang, bool ec, bool readOnly, bool preview, bool allowed)
    {
        Assert.Equal(allowed, RuntimeControlMaintenance.CanUseEc(tongfang, ec, readOnly, preview));
    }

    [Fact]
    public void WujieTableMaintenanceCanRunWithoutTongfangEcHeartbeat()
    {
        Assert.False(RuntimeControlMaintenance.CanUseEc(false, true, false, false));
        Assert.True(RuntimeControlMaintenance.CanMaintainTable(true, true, true, true, false, false));
    }

    [Theory]
    [InlineData(true, true, true, true, false, false, true)]
    [InlineData(false, true, true, true, false, false, false)]
    [InlineData(true, false, true, true, false, false, false)]
    [InlineData(true, true, false, true, false, false, false)]
    [InlineData(true, true, true, false, false, false, false)]
    [InlineData(true, true, true, true, true, false, false)]
    [InlineData(true, true, true, true, false, true, false)]
    public void TableMaintenanceHonorsAllGates(bool ec, bool custom, bool sixteen, bool curve, bool boost, bool applying, bool expected)
    {
        Assert.Equal(expected, RuntimeControlMaintenance.CanMaintainTable(ec, custom, sixteen, curve, boost, applying));
    }

    [Fact]
    public void DisabledIndependentOutputSkipsEveryGpuTableAddress()
    {
        var snapshot = Snapshot();
        var addresses = new List<int>();
        byte? Read(int address)
        {
            addresses.Add(address);
            return address switch { 0xF2F or 0xF5D or 0xF5E or 0xF5F => 160, _ => 40 };
        }
        Assert.True(Match(snapshot, Read, false));
        Assert.DoesNotContain(addresses, address => address is >= 0xF30 and <= 0xF5C);
        Assert.Equal(51, addresses.Count);
    }

    [Fact]
    public void EnabledIndependentOutputIncludesGpuTable()
    {
        int reads = 0;
        bool? result = Match(Snapshot(), address =>
        {
            reads++;
            return address == 0xF2F || address is >= 0xF5D and <= 0xF5F ? (byte)160 : (byte)40;
        }, true);
        Assert.True(result);
        Assert.Equal(96, reads);
    }

    [Fact]
    public void ReadFailureAfterMismatchReturnsUnknown()
    {
        Assert.Null(Match(Snapshot(), address => address == 0xF01 ? null : (byte)0, true));
        Assert.False(Match(Snapshot(), _ => 0, true));
    }

    [Fact]
    public void SharedEcTransactionCanBeReenteredAndReleased()
    {
        Assert.True(EcTransactionGate.TryEnter());
        try
        {
            Assert.True(EcTransactionGate.TryEnter());
            EcTransactionGate.Exit();
        }
        finally
        {
            EcTransactionGate.Exit();
        }
    }

    [Fact]
    public void BackgroundMaintenanceYieldsToExistingTransaction()
    {
        EcTransactionGate.Enter();
        try
        {
            bool entered = true;
            var worker = new Thread(() =>
            {
                bool acquired = EcTransactionGate.TryEnter();
                if (acquired) EcTransactionGate.Exit();
                entered = acquired;
            });
            worker.Start();
            Assert.True(worker.Join(TimeSpan.FromSeconds(5)));
            Assert.False(entered);
        }
        finally
        {
            EcTransactionGate.Exit();
        }
    }

    [Fact]
    public void IncompleteBatchCannotTriggerRepair()
    {
        Assert.Null(Snapshot().MatchesBatch(_ => null, true));
        Assert.Null(Snapshot().MatchesBatch(_ => Array.Empty<byte>(), true));
    }

    private static bool? Match(EcFanTableSnapshot snapshot, Func<int, byte?> read, bool includeGpu)
    {
        return snapshot.MatchesBatch(addresses =>
        {
            var values = new byte[addresses.Length];
            for (int i = 0; i < addresses.Length; i++)
            {
                byte? value = read(addresses[i]);
                if (!value.HasValue) return null;
                values[i] = value.Value;
            }
            return values;
        }, includeGpu);
    }

    private static EcFanTableSnapshot Snapshot()
    {
        byte[] values = new byte[16];
        Array.Fill(values, (byte)40);
        values[15] = 160;
        // 温度及表体采用同一测试值，末点使用独立数组校验复制。
        byte[] table = new byte[16];
        Array.Fill(table, (byte)40);
        var snapshot = new EcFanTableSnapshot(table, table, values, table, table, table, 160, 160);
        values[0] = 255;
        return snapshot;
    }
}
