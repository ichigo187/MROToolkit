using System;
using MROToolkit.Mode;
using MROToolkit.Hardware.FanCurve;

namespace MROToolkit.Hardware;

// 异常表恢复参考 OpenRevo（https://github.com/faintonce/open-revo，GPL-3.0）。
/// <summary>EC 模式下维护已声明的五点表，启动及切档时检查，异常恢复与保存曲线重放共用事务锁。</summary>
internal static class EcFanFivePointMaintenance
{
    private static bool _savedCurveApplied;

    internal static bool Available => TongfangEcControl.Enabled && EcFanFivePoint.InUse
        && BackendRouter.CurrentIdentity.Tongfang1020Family
        && !MROToolkit.Helpers.OfficialConsoleIsolation.EcReadOnly;

    internal static void Start() => Check();

    internal static void Stop()
    {
        EcTransactionGate.Enter();
        try
        {
            _savedCurveApplied = false;
        }
        finally
        {
            EcTransactionGate.Exit();
        }
    }

    internal static void Check()
    {
        if (!Available) return;
        EcTransactionGate.Enter();
        try
        {
            if (!Available) return;
            int modeAddress = DeclarationRuntime.RegisterAddress("performanceMode", "fanMode", 0x751);
            if (!TongfangEcAccess.TryReadByte(modeAddress, out byte mode)
                || (mode & TongfangEcFanControlByte.FanBoostBit) != 0
                || !TongfangEcLegacyPerformanceMode.TryDecodeMode(mode, out int visualMode)
                || !EcFanFivePoint.TryReadRaw(EcFanFivePoint.BaseAddress, ReadValue, out int[] current))
            {
                return;
            }

            string modeId = visualMode switch
            {
                0 => PerfModeDefinition.BuiltInId(PerfModeKind.Balanced),
                1 => PerfModeDefinition.BuiltInId(PerfModeKind.Turbo),
                _ => PerfModeDefinition.BuiltInId(PerfModeKind.Silent)
            };
            PerfModeSettings settings = PerfModeStore.LoadSettings(modeId);
            int[]? saved = settings.FanCurveOn != false
                ? SavedTarget(settings.CpuFanDuty, settings.CpuCurveTemps) : null;
            int[] defaults = Array.Empty<int>();
            if (saved == null && (!EcFanFivePoint.IsValid(current) || _savedCurveApplied))
            {
                int defaultAddress = DeclarationRuntime.RegisterAddress("fanCurve", "defaultBase", 0x789);
                if (!EcFanFivePoint.TryReadRaw(defaultAddress, ReadValue, out defaults)) return;
            }
            int[]? target = ResolveTarget(current, defaults, saved, _savedCurveApplied);
            if (target == null) return;
            if (current.AsSpan().SequenceEqual(target))
            {
                _savedCurveApplied = saved != null;
                return;
            }
            bool applied = EcFanFivePoint.TrySet(target, out string detail);
            if (applied) _savedCurveApplied = saved != null;
            Logger.WriteErrorIfChanged("fan-five-maintenance",
                "[fan] 五点表维护 " + modeId + " · " + (applied ? "已恢复 · " : "未确认 · ") + detail);
        }
        catch (Exception ex)
        {
            Logger.WriteErrorIfChanged("fan-five-maintenance", "[fan] 五点表维护失败：" + ex.Message);
        }
        finally
        {
            EcTransactionGate.Exit();
        }
    }

    private static byte? ReadValue(int address) =>
        TongfangEcAccess.TryReadByte(address, out byte value) ? value : null;

    // 调用方在同一 EC 事务中完成写表及存档后标记，切档时据此交还默认表。
    internal static void NoteSavedCurveApplied() => _savedCurveApplied = true;

    internal static int[]? SavedTarget(int[]? duties, byte[]? temperatures)
    {
        if (duties is not { Length: 5 or 16 }) return null;
        foreach (int duty in duties)
        {
            if (duty is < 0 or > 100) return null;
        }
        int[] target = EcFanFivePoint.Sample(temperatures ?? FanCurveDefaults.CpuTemperatures, duties);
        return EcFanFivePoint.IsValid(target) ? target : null;
    }

    internal static bool TryRestoreDefault(out string detail)
    {
        detail = "五点风扇表不可写";
        if (!Available) return false;
        EcTransactionGate.Enter();
        try
        {
            if (!Available) return false;
            int address = DeclarationRuntime.RegisterAddress("fanCurve", "defaultBase", 0x789);
            if (!EcFanFivePoint.TryReadRaw(address, ReadValue, out int[] defaults))
            {
                detail = "无法读取默认风扇表";
                return false;
            }
            int[] target = DefaultTarget(defaults);
            return EcFanFivePoint.TrySet(target, out detail);
        }
        finally
        {
            EcTransactionGate.Exit();
        }
    }

    internal static int[]? ResolveTarget(int[] current, int[] defaults, int[]? saved, bool savedCurveApplied)
    {
        if (EcFanFivePoint.IsValid(saved)) return (int[])saved!.Clone();
        if (EcFanFivePoint.IsValid(current) && !savedCurveApplied) return null;
        return DefaultTarget(defaults);
    }

    private static int[] DefaultTarget(int[] defaults) =>
        EcFanFivePoint.IsValid(defaults) && defaults[0] > 0
            ? (int[])defaults.Clone() : new[] { 30, 45, 60, 75, 90 };
}
