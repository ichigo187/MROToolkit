using System;
using System.Collections.Generic;
using System.Linq;

namespace MROToolkit.Hardware;

internal sealed partial class RuntimeCpuTuning
{
    private const string IntelVoltageAutoApplyKey = "cpu_intel_voltage_auto_apply";

    internal static bool IntelVoltageAutoApplyEnabled => AppConfig.Is(IntelVoltageAutoApplyKey);

    internal static bool SetIntelVoltageAutoApply(bool enabled)
    {
        lock (SyncRoot)
        {
            AppConfig.Set(IntelVoltageAutoApplyKey, enabled ? 1 : 0);
            return AppConfig.TryFlush();
        }
    }

    internal static IReadOnlyDictionary<string, int> LoadSavedIntelVoltage()
    {
        lock (SyncRoot)
        {
            var offsets = new Dictionary<string, int>();
            foreach (var (id, key, minimum, maximum) in IntelSavedSettings)
            {
                int offset = AppConfig.Get(key, int.MinValue);
                if (offset >= minimum && offset <= maximum)
                {
                    offsets.Add(id, offset);
                }
            }
            return offsets;
        }
    }

    // 保存草稿只写配置。应用单项成功后可用同一路径更新该项的存档。
    internal static bool SaveIntelVoltage(IReadOnlyDictionary<string, int> offsets)
    {
        if (offsets.Count == 0 || offsets.Any(pair =>
                !IntelSavedSettings.Any(option => option.Id == pair.Key
                    && pair.Value >= option.Minimum && pair.Value <= option.Maximum)))
        {
            return false;
        }
        lock (SyncRoot)
        {
            foreach (var (id, key, _, _) in IntelSavedSettings)
            {
                if (offsets.TryGetValue(id, out int offset))
                {
                    AppConfig.Set(key, offset);
                }
            }
            return AppConfig.TryFlush();
        }
    }

    internal CpuTuningResult ApplyAndSaveIntelVoltage(string id, int offset)
    {
        if (!IntelSavedSettings.Any(option => option.Id == id && offset >= option.Minimum && offset <= option.Maximum))
        {
            return new(false, false, "Invalid Intel voltage offset.");
        }
        lock (SyncRoot)
        {
            CpuTuningResult result = Apply(id, offset);
            if (!result.Success || !result.Verified)
            {
                return result;
            }
            return SaveIntelVoltage(new Dictionary<string, int> { [id] = offset })
                ? result : new(false, true, result.Detail + " Could not save the applied offset.");
        }
    }

    internal CpuTuningResult ApplySavedIntelVoltage()
    {
        lock (SyncRoot)
        {
            var offsets = LoadSavedIntelVoltage();
            if (offsets.Count == 0)
            {
                return new(false, false, "No valid saved Intel voltage offsets.");
            }

            // 与打开调节页使用同一套 XTU、驱动和固件能力检查。
            if (_paused is { } paused) return paused;
            CpuTuningProbe probe = ProbeIntelVoltage();
            if (offsets.Any(pair => !probe.Options.Any(option => option.Id == pair.Key && option.CanWrite
                    && pair.Value >= option.Minimum && pair.Value <= option.Maximum && option.Current.HasValue)))
            {
                return new(false, false, "Saved Intel voltage offsets could not be applied. " + probe.Detail);
            }

            var snapshots = new Dictionary<string, ulong>();
            try
            {
                foreach (string id in offsets.Keys)
                {
                    snapshots[id] = id is "intel-core" or "intel-cache"
                        ? _intel!.CaptureOffset(id == "intel-core" ? 0 : 2)
                        : _intelLimits!.Capture(id);
                }
            }
            catch (Exception error)
            {
                return new(false, false, "Could not capture Intel tuning values. " + error.Message);
            }
            var details = new List<string>();
            var applied = new List<string>();
            var previouslyChanged = new HashSet<string>(_changed);
            foreach (var (id, _, _, _) in IntelSavedSettings)
            {
                if (offsets.TryGetValue(id, out int offset))
                {
                    CpuTuningResult result = Apply(id, offset);
                    details.Add(result.Detail);
                    if (!result.Success || !result.Verified)
                    {
                        applied.Reverse();
                        foreach (string appliedId in applied)
                        {
                            try
                            {
                                if (appliedId is "intel-core" or "intel-cache")
                                {
                                    int domain = appliedId == "intel-core" ? 0 : 2;
                                    _intel!.RestoreOffsetSnapshot(domain, (uint)snapshots[appliedId]);
                                    _intel.VerifySettled(domain);
                                }
                                else _intelLimits!.RestoreSnapshot(appliedId, snapshots[appliedId]);
                                if (!previouslyChanged.Contains(appliedId)) _changed.Remove(appliedId);
                                details.Add(appliedId + ": previous value restored (readback verified)");
                            }
                            catch (Exception error)
                            {
                                details.Add(appliedId + ": restore failed: " + error.Message);
                            }
                        }
                        return new(false, false, string.Join(Environment.NewLine, details));
                    }
                    applied.Add(id);
                }
            }
            return new(true, true, string.Join(Environment.NewLine, details));
        }
    }

    private CpuTuningResult ResetIntelVoltageLocked()
    {
        if (_paused is { } paused) return paused;
        if (CheckIntelVoltageAvailability(out string detail) != null)
        {
            return new(false, false, detail);
        }
        CpuTuningResult result = RestoreIntelVoltageLocked();
        if (result.Success && result.Verified && LoadSavedIntelVoltage().Count > 0)
        {
            foreach (var (_, key, _, _) in IntelSavedSettings)
            {
                AppConfig.Remove(key);
            }
            if (!AppConfig.TryFlush())
            {
                return new(false, true, result.Detail + " Could not persist removal of the saved offsets.");
            }
        }
        return result;
    }

    private static CpuTuningResult AutoApplyIntelVoltage(CpuCoShutdownVerdict guard, bool simulate)
    {
        if (!IntelVoltageAutoApplyEnabled)
        {
            return new(false, false, "Intel voltage startup auto-apply is off.");
        }
        if (guard == CpuCoShutdownVerdict.Abnormal)
        {
            if (!simulate)
            {
                SkippedByGuard = true;
                SetIntelVoltageAutoApply(false);
            }
            return new(false, false, "Intel voltage auto-apply skipped after an unclean shutdown.");
        }
        if (simulate)
        {
            return new(false, false, "Intel voltage startup simulation: no driver connection or voltage write.");
        }
        if (LoadSavedIntelVoltage().Count == 0)
            return new(false, false, "No valid saved Intel voltage offsets.");
        if (CheckIntelVoltageAvailability(out string detail) != null)
            return new(false, false, detail);
        return Instance.ApplySavedIntelVoltage();
    }
}
