namespace MROToolkit.Desktop.Services;

/// <summary>显卡遥测安全策略入口，进程隔离由 Core 的显卡子进程服务统一管理。</summary>
internal static class NvmlSafetyPolicy
{
    internal static void Apply()
    {
        // GPU 原生采样与 nvidia-smi 已分别隔离，无需按机型禁用主进程的采样入口。
    }
}
