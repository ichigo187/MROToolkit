using System;
using System.Collections.Generic;
using System.Threading;
using MROToolkit.Hardware.FanCurve;

namespace MROToolkit.Hardware;

/// <summary>无界 X 系自定义档的 CPU 16 点风扇表控制。</summary>
internal sealed class WujieFanEcController : IDisposable
{
    private const int MinimumCurvePoints = 4;

    private enum ControlBackend { Table, Unavailable }

    private readonly object _gate = new();
    private ControlBackend _backend = ControlBackend.Unavailable;
    private int _tableLatchBase;
    private int _tableIsolateBase;
    private bool _tableActive;
    private bool _customModeSet;
    private bool _running;
    private byte[] _cpuTemps = Array.Empty<byte>();
    private int[] _cpuDuties = Array.Empty<int>();
    private EcFanTableSnapshot? _tableSnapshot;
    private string? _modeId;

    private static WujieFanEcController? _active;
    private static string? _activeSignature;
    private static readonly object RecoveryGate = new();
    private static PendingStart? _pendingStart;
    private static Timer? _recoveryTimer;
    private static int _recoveryAttempts;
    private const int RecoveryIntervalMs = 60000;
    private const int RecoveryAttemptLimit = 30;

    private sealed class PendingStart
    {
        internal byte[] CpuTemps = Array.Empty<byte>();
        internal int[] CpuDuties = Array.Empty<int>();
    }

    internal string LastDetail { get; private set; } = "";
    internal bool Running => _running;
    internal static bool SoftwareFanActive => _active?.Running == true;

    internal static byte[] DefaultTemperatures() => (byte[])FanCurveDefaults.WujieCpuTemperatures.Clone();
    internal static byte[] DefaultGpuTemperatures() => (byte[])FanCurveDefaults.WujieGpuTemperatures.Clone();

    internal bool Start(byte[] cpuTemps, int[] cpuDuties, bool independent, byte[] gpuTemps, int[] gpuDuties, out string detail)
    {
        EcTransactionGate.Enter();
        try
        {
            return StartCore(cpuTemps, cpuDuties, independent, gpuTemps, gpuDuties, out detail);
        }
        finally
        {
            EcTransactionGate.Exit();
        }
    }

    private bool StartCore(byte[] cpuTemps, int[] cpuDuties, bool independent, byte[] gpuTemps, int[] gpuDuties, out string detail)
    {
        if (!WujieFanEc.IsWujiePlatform())
        {
            detail = "不是无界机型";
            return false;
        }
        if (!PadCurve(cpuTemps, cpuDuties, out byte[] paddedTemps, out int[] paddedDuties))
        {
            detail = "CPU 曲线有效点太少（少于 " + MinimumCurvePoints + " 点）";
            return false;
        }
        string signature = BuildSignature(paddedTemps, paddedDuties);
        if (_active != null && string.Equals(_activeSignature, signature, StringComparison.Ordinal))
        {
            _active._modeId = Mode.PerfModeService.Instance?.PendingModeId ?? Mode.PerfModeStore.ActiveModeId;
            detail = "已接管（复用现有会话）";
            return true;
        }
        if (!AcpiDriverEc.IsAvailable())
        {
            AcpiDriverInstaller.EnsureInstalled(force: false, out _);
        }
        if (!EcIo.TrySelect(out string transportDetail))
        {
            ArmChannelRecovery(paddedTemps, paddedDuties);
            detail = "无可用 EC 通道（" + transportDetail + "）";
            return false;
        }
        if (!SelectBackend(out int latchBase, out int isolateBase, out string backendDetail))
        {
            ArmChannelRecovery(paddedTemps, paddedDuties);
            detail = backendDetail;
            return false;
        }
        StopActive("被新的曲线控制器替换");
        lock (_gate)
        {
            _cpuTemps = paddedTemps;
            _cpuDuties = paddedDuties;
            _backend = ControlBackend.Table;
            _tableLatchBase = latchBase;
            _tableIsolateBase = isolateBase;
            _tableActive = false;
            _running = true;
            _active = this;
            if (!ApplyTable("启动"))
            {
                Stop("16 点风扇表写入失败");
                detail = "16 点 CPU 风扇表写入失败";
                return false;
            }
        }
        ClearChannelRecovery("已接管");
        _activeSignature = signature;
        _modeId = Mode.PerfModeService.Instance?.PendingModeId ?? Mode.PerfModeStore.ActiveModeId;
        RuntimeControlMaintenance.Start(Program.hw);
        detail = "已启动（" + EcIo.Detail + " · " + backendDetail + " · CPU 16 点表 · 独立控制已关闭）";
        Logger.WriteLine("[fan] 无界 EC 曲线启动：" + detail);
        return true;
    }

    internal void Stop(string reason)
    {
        EcTransactionGate.Enter();
        try
        {
            StopCore(reason);
        }
        finally
        {
            EcTransactionGate.Exit();
        }
    }

    private void StopCore(string reason)
    {
        bool release;
        lock (_gate)
        {
            release = _tableActive;
            _running = false;
            _tableActive = false;
        }
        if (_customModeSet)
        {
            EcIo.TryWriteByte(WujieFanEc.RegisterCustomMode, 0x40, out _);
            _customModeSet = false;
        }
        if (release)
        {
            ReleaseTable(reason);
        }
        if (reason.Length > 0) LastDetail = reason;
        if (ReferenceEquals(_active, this))
        {
            _active = null;
            _activeSignature = null;
        }
    }

    public void Dispose()
    {
        Stop("窗口关闭");
    }

    internal static void StopActive(string reason)
    {
        ClearChannelRecovery(reason);
        _active?.Stop(reason);
    }

    internal static bool TryRestoreFirmwareControl(out string detail)
    {
        EcTransactionGate.Enter();
        try
        {
            ClearChannelRecovery("恢复默认");
            WujieFanEcController? controller = _active;
            if (controller == null)
            {
                detail = "未接管风扇表";
                return true;
            }
            return controller.TryReleaseFirmwareControl(EcIo.TryWriteSequence, out detail);
        }
        finally
        {
            EcTransactionGate.Exit();
        }
    }

    internal delegate bool ReleaseSequenceWriter(IReadOnlyList<EcWriteStep> writes,
        IReadOnlyList<EcVerifyStep> checks, out string detail);

    internal bool TryReleaseFirmwareControl(ReleaseSequenceWriter writeSequence, out string detail)
    {
        lock (_gate)
        {
            List<EcWriteStep> writes = new()
            {
                new(WujieFanEc.RegisterFanTableLatch, _tableLatchBase),
                new(WujieFanEc.RegisterFanIsolate, _tableIsolateBase)
            };
            List<EcVerifyStep> checks = new()
            {
                new(WujieFanEc.RegisterFanTableLatch, _tableLatchBase),
                new(WujieFanEc.RegisterFanIsolate, _tableIsolateBase)
            };
            if (_customModeSet)
            {
                writes.Add(new(WujieFanEc.RegisterCustomMode, 0x40));
                checks.Add(new(WujieFanEc.RegisterCustomMode, 0x40));
            }
            if (!writeSequence(writes, checks, out detail)) return false;
            _running = false;
            _tableActive = false;
            _customModeSet = false;
            _tableSnapshot = null;
            _active = null;
            _activeSignature = null;
            detail = "风扇已交回固件控制";
            return true;
        }
    }

    internal static void MaintainActiveTable() => _active?.VerifyTable();

    private void VerifyTable()
    {
        lock (_gate)
        {
            if (!_running || !_tableActive || _tableSnapshot == null
                || Program.hw is not { IsSoftwareCustomModeActive: true } hw
                || !RuntimeControlMaintenance.TableMaintenanceAllowed(hw)
                || !string.Equals(_modeId, Mode.PerfModeStore.ActiveModeId, StringComparison.Ordinal)
                || Mode.PerfModeStore.LoadSettings(_modeId).FanCurveOn == false) return;
            if (!TryRead(0x751, out int boost) || (boost & 0x40) != 0) return;
            bool? matches = _tableSnapshot.MatchesBatch(ReadSnapshotBytes, includeGpu: false);
            if (!matches.HasValue
                || !TryRead(WujieFanEc.RegisterCustomMode, out int custom)
                || !TryRead(WujieFanEc.RegisterFanTableLatch, out int latch)) return;
            if (matches.Value && (custom & 0x01) != 0 && (latch & WujieFanEc.TableLatchBit) != 0) return;
            _customModeSet = (custom & 0x01) != 0;
            bool applied = ApplyTable("低频回读修复");
            Logger.WriteErrorIfChanged("wujie-fan-maintenance", "[fan] 无界 16 点表维护=" + applied);
        }
    }

    private static byte[]? ReadSnapshotBytes(int[] addresses) =>
        AcpiDriverEc.TryReadMany(addresses, out byte[] values) ? values : null;

    private bool SelectBackend(out int latchBase, out int isolateBase, out string detail)
    {
        latchBase = 0;
        isolateBase = 0;
        if (!EcIo.TryReadByte(WujieFanEc.RegisterFanTableLatch, out int latch, out string latchDetail))
        {
            detail = "CPU 风扇表不可用：读取锁存位失败（" + latchDetail + "）";
            return false;
        }
        if (!EcIo.TryReadByte(WujieFanEc.RegisterFanIsolate, out int isolate, out string isolateDetail))
        {
            detail = "CPU 风扇表不可用：读取隔离位失败（" + isolateDetail + "）";
            return false;
        }
        latchBase = latch & ~WujieFanEc.TableLatchBit;
        isolateBase = isolate & ~0x80;
        detail = "CPU 16 点表（仅 CPU 温度轴/占空比表）";
        return true;
    }

    private bool ApplyTable(string reason)
    {
        if (!_running || _backend != ControlBackend.Table) return false;
        byte[] cpuUp = BuildCpuUpTemps(_cpuTemps);
        byte[] cpuDown = BuildCpuDownTemps(cpuUp);
        byte[] cpuDuty = BuildDuty(_cpuDuties);
        List<EcWriteStep> steps = new(16 * 3 + 6);
        for (int i = 0; i < 16; i++) steps.Add(new EcWriteStep(WujieFanEc.RegisterCpuUpT + i, cpuUp[i]));
        for (int i = 0; i < 16; i++) steps.Add(new EcWriteStep(WujieFanEc.RegisterCpuDownT + i, cpuDown[i]));
        for (int i = 0; i < 16; i++) steps.Add(new EcWriteStep(WujieFanEc.RegisterFanTableFan1 + i, cpuDuty[i]));
        int maxDuty = Math.Max(WujieFanEc.FanTableCtrlFloor, (int)cpuDuty[15]);
        steps.Add(new EcWriteStep(WujieFanEc.RegisterFanTableMax1, maxDuty));
        steps.Add(new EcWriteStep(WujieFanEc.RegisterFanTableMax2, maxDuty));
        steps.Add(new EcWriteStep(WujieFanEc.RegisterFanTableCtrl, maxDuty));
        steps.Add(new EcWriteStep(WujieFanEc.RegisterFanIsolate, _tableIsolateBase));
        steps.Add(new EcWriteStep(WujieFanEc.RegisterFanTableLatch, _tableLatchBase));
        steps.Add(new EcWriteStep(WujieFanEc.RegisterFanTableLatch, _tableLatchBase | WujieFanEc.TableLatchBit, WujieFanEc.TableLatchPulseMs));
        if (!_customModeSet) _customModeSet = EcIo.TryWriteByte(WujieFanEc.RegisterCustomMode, 0x41, out _);
        if (!EcIo.TryWriteSequence(steps, new[]
        {
            new EcVerifyStep(WujieFanEc.RegisterFanIsolate, _tableIsolateBase),
            new EcVerifyStep(WujieFanEc.RegisterFanTableLatch, _tableLatchBase | WujieFanEc.TableLatchBit)
        }, out string detail))
        {
            Logger.WriteError("[fan] 无界 CPU 风扇表写入失败（" + reason + "）：" + detail);
            return false;
        }
        _tableSnapshot = new EcFanTableSnapshot(cpuUp, cpuDown, cpuDuty, null, null, null, maxDuty, maxDuty);
        _tableActive = true;
        Logger.WriteLineIfChanged("wujie-fan-cpu-table", "[fan] 无界 CPU 16 点风扇表已写入（" + reason + "）");
        return true;
    }

    private static bool TryRead(int address, out int value) => EcIo.TryReadByte(address, out value, out _);

    private void ReleaseTable(string reason)
    {
        List<EcWriteStep> steps = new()
        {
            new(WujieFanEc.RegisterFanTableLatch, _tableLatchBase),
            new(WujieFanEc.RegisterFanIsolate, _tableIsolateBase)
        };
        EcIo.TryWriteSequence(steps, Array.Empty<EcVerifyStep>(), out _);
        Logger.WriteLine("[fan] 无界 CPU 风扇表已交还 EC（" + reason + "）");
    }

    private static byte[] BuildCpuUpTemps(byte[] temps)
    {
        byte[] result = new byte[16];
        for (int i = 0; i < result.Length; i++) result[i] = i < temps.Length ? temps[i] : temps[^1];
        return result;
    }

    private static byte[] BuildCpuDownTemps(byte[] up)
    {
        byte[] result = new byte[16];
        for (int i = 0; i < result.Length; i++)
        {
            int current = up[i] == byte.MaxValue ? 0 : up[i];
            int previous = i == 0 || up[i - 1] == byte.MaxValue ? current : up[i - 1];
            result[i] = (byte)Math.Max(0, Math.Min(current, previous));
        }
        return result;
    }

    private static byte[] BuildDuty(int[] duties)
    {
        byte[] result = new byte[16];
        int running = 0;
        for (int i = 0; i < result.Length; i++)
        {
            int percent = i < duties.Length ? duties[i] : duties[^1];
            running = Math.Max(running, Math.Clamp(percent, 0, 100) * 2);
            result[i] = (byte)running;
        }
        return result;
    }

    private static bool PadCurve(byte[] temps, int[] duties, out byte[] paddedTemps, out int[] paddedDuties)
    {
        paddedTemps = Array.Empty<byte>();
        paddedDuties = Array.Empty<int>();
        if (temps == null || duties == null) return false;
        int valid = 0;
        for (int i = 0; i < Math.Min(temps.Length, duties.Length) && temps[i] != byte.MaxValue; i++) valid++;
        if (valid < MinimumCurvePoints) return false;
        paddedTemps = new byte[16];
        paddedDuties = new int[16];
        for (int i = 0; i < 16; i++)
        {
            int source = Math.Min(i, valid - 1);
            paddedTemps[i] = temps[source];
            paddedDuties[i] = duties[Math.Min(source, duties.Length - 1)];
        }
        return true;
    }

    private static string BuildSignature(byte[] temps, int[] duties) => string.Join(',', temps) + "|" + string.Join(',', duties);

    private static void ArmChannelRecovery(byte[] temps, int[] duties)
    {
        lock (RecoveryGate)
        {
            _pendingStart = new PendingStart { CpuTemps = (byte[])temps.Clone(), CpuDuties = (int[])duties.Clone() };
            _recoveryAttempts = 0;
            _recoveryTimer ??= new Timer(_ => RetryChannelRecovery(), null, RecoveryIntervalMs, RecoveryIntervalMs);
        }
    }

    private static void ClearChannelRecovery(string reason)
    {
        lock (RecoveryGate)
        {
            _pendingStart = null;
            _recoveryTimer?.Dispose();
            _recoveryTimer = null;
        }
    }

    private static void RetryChannelRecovery()
    {
        PendingStart? pending;
        lock (RecoveryGate)
        {
            pending = _pendingStart;
            if (pending == null || ++_recoveryAttempts > RecoveryAttemptLimit)
            {
                _pendingStart = null;
                _recoveryTimer?.Dispose();
                _recoveryTimer = null;
                return;
            }
            if (!AcpiDriverEc.IsAvailable())
            {
                AcpiDriverInstaller.EnsureInstalled(force: false, out _);
                if (!AcpiDriverEc.IsAvailable()) return;
            }
            _pendingStart = null;
            _recoveryTimer?.Dispose();
            _recoveryTimer = null;
        }
        WujieFanEcController controller = new();
        controller.Start(pending.CpuTemps, pending.CpuDuties, false, Array.Empty<byte>(), Array.Empty<int>(), out _);
    }
}
