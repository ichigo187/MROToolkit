using MROToolkit.Hardware;

namespace MROToolkit.Desktop.Services;

/// <summary>GCU 桥接已连接但主控制端长时间未提供有效档位状态时，供界面显示异常提示。</summary>
internal sealed class GcuControlHealthMonitor
{
    private readonly GcuControlReadiness _readiness = new();

    internal static long Generation(BackendProbe? probe) => probe?.Hw?.ConnectionGeneration ?? 0;

    internal void Reset() => _readiness.Observe(false, false, 0);

    internal bool Observe(BackendProbe? probe, bool monitored, long nowMs) =>
        _readiness.Observe(monitored, probe?.Hw?.OperatingMode is >= 0 and <= 3, nowMs);

    internal static bool IsReady(BackendProbe? probe, long generation)
    {
        if (probe == null) return false;
        MechrevoHw? hw = probe.Hw;
        return hw != null && hw.ConnectionGeneration == generation && probe.IsGcuConnected
            && hw.OperatingMode is >= 0 and <= 3;
    }
}
