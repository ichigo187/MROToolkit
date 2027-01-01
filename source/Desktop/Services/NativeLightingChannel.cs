namespace MROToolkit.Desktop.Services;

internal sealed record NativeLightingEffect(string Id, string Name, string Category);

/// <summary>新版灯光界面与现有编辑器共享选择和参数，下发仍由通道编辑器负责。</summary>
internal sealed record NativeLightingChannel(
    string Topic,
    string Title,
    IReadOnlyList<NativeLightingEffect> Effects,
    Func<string?> SelectedEffect,
    Action<string> SelectEffect,
    PerKeyRgbView? Keyboard = null,
    Func<System.Windows.Media.Color>? SingleZoneColor = null,
    bool SingleZoneLayout = false,
    bool CustomContent = false);
