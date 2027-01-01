using System;
using System.Threading.Tasks;
using MROToolkit.Hardware;

namespace MROToolkit.Gpu;

/// <summary>GPU 快照异步采集，与主进程的 CPU 采样独立，过期结果不继续显示。</summary>
internal static class IsolatedGpuTelemetry
{
    private static readonly object Gate = new();
    private static Task<GpuWorkerResponse> _pending;
    private static LhmGpuSnapshot _snapshot;
    private static long _snapshotAt;
    private static long _requestedAt;
    private static bool _readingHardware;

    internal static LhmGpuSnapshot Read()
    {
        lock (Gate)
        {
            DgpuPresence nvidia = GpuRouteProbe.ReadNvidiaPowerState(out bool awake);
            bool canRead = nvidia == DgpuPresence.Absent || awake;
            if (_pending is { IsCompleted: true })
            {
                GpuWorkerResponse result = _pending.GetAwaiter().GetResult();
                if (result.Success && result.Telemetry != null)
                {
                    _snapshot = result.Telemetry;
                    _snapshotAt = Environment.TickCount64;
                }
                _pending = null;
            }
            if (!canRead)
            {
                _snapshot = null;
                if (_pending == null && _readingHardware)
                {
                    _pending = Task.Run(() => GpuWorkerServices.Native.Execute(new("lhm-release")));
                    _readingHardware = false;
                }
                return null;
            }
            long now = Environment.TickCount64;
            if (_pending == null && now - _requestedAt >= (nvidia == DgpuPresence.Present ? 3000 : 1000))
            {
                _requestedAt = now;
                _readingHardware = true;
                _pending = Task.Run(() => GpuWorkerServices.Native.Execute(new("lhm-read")));
            }
            return now - _snapshotAt <= 5000 ? _snapshot : null;
        }
    }
}
