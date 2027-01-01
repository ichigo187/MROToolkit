using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MROToolkit.Mode;

namespace MROToolkit.Hardware;

/// <summary>双风扇独立输出的偏好及自定义档入口。</summary>
internal static class FanIndependentOutput
{
    private const string ConfigKey = "fan_independent_output";
    private static readonly SemaphoreSlim ApplyGate = new(1, 1);

    internal static bool Available(MechrevoHw? hw) => CanConfigure(hw?.IsTongfangFamily == true,
        DeclarationRuntime.Param("fanCurve", "independentOutput"));

    internal static bool CanConfigure(bool tongfang, string? declared) => tongfang
        && !string.Equals(declared, "0", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(declared, "false", StringComparison.OrdinalIgnoreCase);

    internal static bool Enabled(MechrevoHw? hw) => Available(hw) && AppConfig.Get(ConfigKey, 1) != 0;

    internal static bool IsCustomActive => ModeSettings.Modes.Any(mode => mode.IsCustom
        && string.Equals(mode.Id, PerfModeService.Instance?.ActiveModeId ?? ModeSettings.ActiveModeId, StringComparison.Ordinal));

    internal static async Task<bool> SetPreferenceAsync(MechrevoHw? hw, bool on)
    {
        if (!Available(hw)) return false;
        AppConfig.Set(ConfigKey, on ? 1 : 0);
        AppConfig.Flush();
        return !IsCustomActive || await ApplyAsync(hw!, on).ConfigureAwait(false);
    }

    internal static async Task<bool> ApplyOnCustomEntryAsync(MechrevoHw? hw)
    {
        if (!Enabled(hw)) return true;
        return await ApplyAsync(hw!, true, customEntry: true).ConfigureAwait(false);
    }

    private static async Task<bool> ApplyAsync(MechrevoHw hw, bool on, bool customEntry = false)
    {
        await ApplyGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!Available(hw) || (!customEntry && !IsCustomActive) || on != Enabled(hw)) return true;
            if (hw.IsGcuConnected && !TongfangControlModeService.IsEcMode)
            {
                if (hw.FanRespectiveSeen && hw.FanRespective == on) return true;
                return await MechrevoService.SwitchFanRespective(hw, on).ConfigureAwait(false);
            }
            if (!TongfangControlModeService.IsEcMode && !hw.IsNucUmiFamily) return false;
            return await Task.Run(() => NucFanTable.TrySetFanIsolated(on, out _)).ConfigureAwait(false);
        }
        finally
        {
            ApplyGate.Release();
        }
    }
}
