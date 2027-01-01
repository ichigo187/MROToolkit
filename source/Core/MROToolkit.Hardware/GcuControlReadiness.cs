namespace MROToolkit.Hardware;

/// <summary>桥接已连接时，等待主控制端提供有效档位状态。</summary>
internal sealed class GcuControlReadiness
{
    private long? _waitingSince;

    internal bool Observe(bool monitored, bool hasOperatingMode, long nowMs)
    {
        if (!monitored || hasOperatingMode)
        {
            _waitingSince = null;
            return false;
        }
        _waitingSince ??= nowMs;
        return nowMs - _waitingSince.Value >= 60000;
    }
}
