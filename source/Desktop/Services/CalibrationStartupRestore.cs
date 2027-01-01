using System;
using System.IO;
using System.Threading.Tasks;
using MROToolkit;
using MROToolkit.Display;

namespace MROToolkit.Desktop.Services;

/// <summary>
/// 屏幕校色开机重放：仅在“开机自动应用校色”开启且上次校色为启用状态时，
/// 按已保存的档位与自定义 ICC 重新应用一次。
/// </summary>
internal static class CalibrationStartupRestore
{
    internal static async Task RunOnceAsync()
    {
        if (!AppConfig.Is("calib_apply_on_startup"))
        {
            Logger.WriteLine("[calib-restore] 未开启开机自动应用校色，跳过");
            return;
        }
        if (!AppConfig.Exists("calib_enabled") || !AppConfig.Is("calib_enabled"))
        {
            Logger.WriteLine("[calib-restore] 上次校色为关闭状态，跳过");
            return;
        }

        if (!WpfBackend.CanApplyCalibration())
        {
            Logger.WriteLine("[calib-restore] 内屏已关闭，跳过校色恢复");
            return;
        }
        int mode = AppConfig.Exists("calib_mode") ? AppConfig.Get("calib_mode") : 1;
        if (mode <= 0) mode = 1;
        try
        {
            bool ok;
            if (mode == 999)
            {
                string name = AppConfig.GetString("calib_custom_icc") ?? "";
                string path = string.IsNullOrWhiteSpace(name)
                    ? ""
                    : Path.Combine(IccHelper.CustomIccDir, name);
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    Logger.WriteError("[calib-restore] 自定义 ICC 文件不存在：" + name);
                    return;
                }
                ok = await Task.Run(() => IccHelper.ApplyIcc(path)).ConfigureAwait(false);
            }
            else
            {
                bool nuc = WpfBackend.Hw?.IsNucUmiFamily == true;
                bool ecLocal = WpfBackend.EcModeActive || !WpfBackend.MachineGcuConnected;
                if (nuc)
                {
                    ok = await ApplyNucAsync(mode).ConfigureAwait(false);
                }
                else if (ecLocal)
                {
                    ok = await ApplyLocalAsync(mode).ConfigureAwait(false);
                }
                else
                {
                    var snapshot = await GcuIccProfileAssociator.CaptureAsync("startup-calib").ConfigureAwait(false);
                    ok = WpfBackend.Service != null
                        && await WpfBackend.Service.SetColorCalibration(mode).ConfigureAwait(false);
                    if (ok && snapshot != null)
                    {
                        GcuIccProfileAssociator.ApplyAfterCalibrationOnDetached(snapshot, "startup-calib");
                    }
                }
            }
            Logger.WriteLine("[calib-restore] 开机应用校色 mode=" + mode + " ⇒ " + (ok ? "成功" : "失败"));
        }
        catch (Exception ex)
        {
            Logger.WriteError("[calib-restore] 开机应用校色失败：" + ex.GetType().Name + " " + ex.Message);
        }
    }

    private static async Task<bool> ApplyNucAsync(int mode)
    {
        if (mode <= 1)
        {
            string factory = IccHelper.EnsureFactoryIccBound();
            string path = string.IsNullOrWhiteSpace(factory)
                ? ""
                : Path.Combine(IccHelper.OfficialIccDir, factory);
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                return await Task.Run(() => IccHelper.ApplyIcc(path)).ConfigureAwait(false);
            }
            await Task.Run(IccHelper.ClearAllIcc).ConfigureAwait(false);
            return true;
        }
        return false;
    }

    private static async Task<bool> ApplyLocalAsync(int mode)
    {
        string selected = mode <= 1
            ? IccHelper.ResolveDefaultIccFile()
            : (IccHelper.FindStandardIcc(mode) ?? "");
        string path = string.IsNullOrWhiteSpace(selected)
            ? ""
            : Path.Combine(IccHelper.OfficialIccDir, selected);
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            return await Task.Run(() => IccHelper.ApplyIcc(path)).ConfigureAwait(false);
        }
        if (mode <= 1)
        {
            await Task.Run(IccHelper.ClearAllIcc).ConfigureAwait(false);
            return true;
        }
        return false;
    }
}
