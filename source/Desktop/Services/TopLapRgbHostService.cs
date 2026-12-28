using System;
using System.Threading.Tasks;
using System.Windows;

namespace MROToolkit.Desktop.Services;

/// <summary>灯光控制已由主程序接管。该兼容层保留旧调用点，避免旧界面在迁移期间启动外部宿主。</summary>
internal static class TopLapRgbHostService
{
    internal static bool Initialized => false;
    internal static bool OwnsKeyboard => false;
    internal static bool OwnsLogoLight => false;
    internal static bool IsKeyboardLightingTopLapRgbSelected => false;
    internal static string StatusMessage { get; private set; } = string.Empty;
    internal static string? ConsoleUrl => null;
    internal static event Action? StateChanged;
    private static void NotifyStateChanged() => StateChanged?.Invoke();

    internal static Task<bool> InitializeAsync() => Task.FromResult(false);
    internal static bool Shutdown() => true;
    internal static void RollbackToLegacyKeyboardLighting() { }
    internal static Task<bool> SwitchToTopLapRgbAsync() => Task.FromResult(false);
    internal static Task<bool> SwitchToLegacyAsync() => Task.FromResult(true);
    internal static bool TryGetConsoleBrightnessPercent(out int percent) { percent = -1; return false; }
    internal static bool PublishAcpiKey(int code, out int brightnessPercent) { brightnessPercent = -1; return false; }
    internal static bool TryOpenConsoleFromLightingEntry(Window? owner = null) => false;
    internal static Task<bool> OpenFromKeyboardEditorAsync(Window? owner = null) => Task.FromResult(false);
    internal static void OpenConsole(Window? owner = null) { }
}
