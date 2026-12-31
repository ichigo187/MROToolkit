using System.Threading;

namespace MROToolkit.Hardware;

/// <summary>自定义激活后暂停内置档位读取，明确切出时放行回读确认。</summary>
internal sealed class CustomModeProtection
{
    private int _active;
    internal bool Active => Volatile.Read(ref _active) != 0;
    internal void SetActive(bool active) => Volatile.Write(ref _active, active ? 1 : 0);

    internal static bool ShouldSuspend(bool active, bool switchPending, int expectedOperatingMode) =>
        active && !(switchPending && expectedOperatingMode is >= 0 and <= 2);
}
