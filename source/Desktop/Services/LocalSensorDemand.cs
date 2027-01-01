using System;
using System.Threading.Tasks;
using MROToolkit;

namespace MROToolkit.Desktop.Services;

/// <summary>串行执行 WPF 的本地采样启停，按最新可见性需求收敛。</summary>
internal static class LocalSensorDemand
{
    private static readonly object Gate = new();
    private static (bool Display, bool FanTemperature) _requested;
    private static (bool Display, bool FanTemperature)? _applied = (false, false);
    private static bool _stopping;
    private static Task? _worker;
    private static Task? _shutdownTask;

    internal static void Request(bool enabled)
    {
        lock (Gate)
        {
            _requested.Display = enabled;
            QueueLatest();
        }
    }

    internal static void RequestForFanCurve(bool enabled)
    {
        lock (Gate)
        {
            _requested.FanTemperature = enabled;
            QueueLatest();
        }
    }

    private static void QueueLatest()
    {
        if (_stopping) return;
        if (_worker == null && _applied != _requested)
            _worker = Task.Run(ApplyLatest);
    }

    internal static void Shutdown()
    {
        Task cleanup;
        lock (Gate)
        {
            _stopping = true;
            Task? worker = _worker;
            cleanup = _shutdownTask ??= Task.Run(async () =>
            {
                try
                {
                    if (worker != null) await worker.ConfigureAwait(false);
                }
                finally
                {
                    HardwareControl.DisableLocalMonitoring();
                }
            });
        }
        try
        {
            if (!cleanup.Wait(TimeSpan.FromSeconds(2)))
                Logger.WriteLine("[shutdown] 本地采样清理超时，继续退出");
        }
        catch (Exception ex)
        {
            Logger.WriteLine("[shutdown] 本地采样清理失败：" + ex.GetBaseException().Message);
        }
    }

    private static void ApplyLatest()
    {
        while (true)
        {
            (bool Display, bool FanTemperature) demand;
            lock (Gate)
            {
                if (_stopping || _applied == _requested)
                {
                    _worker = null;
                    return;
                }
                demand = _requested;
            }

            bool succeeded = Apply(demand.Display, demand.FanTemperature);
            lock (Gate)
            {
                _applied = succeeded ? demand : null;
                if (!succeeded && demand == _requested)
                {
                    // 由下一次需求检查重试，避免失败时在后台空转。
                    _worker = null;
                    return;
                }
            }
        }
    }

    private static bool Apply(bool display, bool fanTemperature)
    {
        try
        {
            HardwareControl.SetLocalMonitoringDemand(display, fanTemperature);
            Logger.WriteLine($"[sensor-demand] display={display} · fanTemperature={fanTemperature}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLineIfChanged("sensor-demand-failure", "[sensor-demand] 采样启停失败：" + ex.Message);
            return false;
        }
    }
}
