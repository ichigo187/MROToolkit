using System;
using System.Threading.Tasks;
using MROToolkit.Hardware;

namespace MROToolkit.Desktop.Services;

internal static class DisplayEffectStartupRestore
{
    internal static async Task RunOnceAsync(MechrevoHw hw)
    {
        if (!AppConfig.Is("display_effect")) return;
        string mode = AppConfig.GetString("display_effect_mode") ?? "";
        if (string.IsNullOrWhiteSpace(mode)) mode = "VibrantMode";
        try
        {
            var probe = new BackendProbe(hw, WpfBackend.Service);
            bool applied = await probe.ApplyDisplayEffectAsync(true, mode).ConfigureAwait(false);
            if (applied)
                Logger.WriteLine("[display-effect-restore] 启动恢复成功，档位=" + mode);
            else
                Logger.WriteError("[display-effect-restore] 启动恢复失败，档位=" + mode);
        }
        catch (Exception ex)
        {
            Logger.WriteError("[display-effect-restore] 启动恢复失败：" + ex.Message);
        }
    }
}
