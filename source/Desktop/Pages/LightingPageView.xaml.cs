using System.Windows;
using System.Windows.Controls;
using System.Text.Json.Nodes;
using MROToolkit.Contracts;
using MROToolkit.Desktop.Services;
using MROToolkit.Desktop.Resources;

namespace MROToolkit.Desktop.Pages;

public partial class LightingPageView : UserControl
{
    private void LightingConfigButton_Click(object sender, RoutedEventArgs e)
    {
        if (LightingConfigButton.Visibility == Visibility.Visible)
            Console?.ToggleLightingConfig(LightingConfigButton);
    }

    private void UpdateLightingControlVisibility(bool tlr)
    {
        UsesTlrControl = tlr;
        LightingConfigButton.Visibility = tlr ? Visibility.Visible : Visibility.Collapsed;
        if (!tlr) Console?.CloseLightingConfig();
        LightingIdleControls.Visibility = HideLegacyIdleControls || tlr || WpfBackend.UsesIp3Backlight || WpfBackend.KeyboardLightHardwareAutonomous
            ? Visibility.Collapsed : Visibility.Visible;
        LightingOffBatteryToggle.Visibility = HideLegacyIdleControls || tlr || WpfBackend.KeyboardLightHardwareAutonomous ? Visibility.Collapsed : Visibility.Visible;
    }
    internal bool HideLegacyIdleControls { get; set; }
    internal bool UsesTlrControl { get; private set; }
    internal LightingConsoleView? Console { get; }
    internal event Action? LightingDevicesChanged;
    private ILightingBackend? _backend;
    private string? _keyboardKey = "mrt";
    private string? _deviceSignature;
    private bool _updatingDevices;
    private bool _loadingDevices;
    private bool _updatingFrameRate;
    private string? _frameRateDeviceKey;

    public LightingPageView()
    {
        InitializeComponent();
        if (WpfBackend.LightingUiPreviewMode)
        {
            Content = new LightingConsoleView();
            return;
        }
        ((Panel)LightingTypeBar.Parent).Children.Remove(LightingTypeBar);
        ((Panel)LightingCardsGrid.Parent).Children.Remove(LightingCardsGrid);
        Console = new LightingConsoleView();
        Console.MountBuiltInControls(LightingTypeBar, LightingCardsGrid);
        Console.NativeTopicChanged += topic =>
        {
            if (IsLoaded && TopLapLightingService.SupportsBuiltInKeyboard != TopLapLightingService.OwnsKeyboard)
                _ = LoadDevicesAsync();
            else if (!ReferenceEquals(_backend, TopLapLightingService.Backend))
            {
                if (_backend != null) _backend.DevicesChanged -= DevicesChanged;
                _backend = TopLapLightingService.Backend;
                if (IsLoaded && _backend != null) _backend.DevicesChanged += DevicesChanged;
                RefreshDevices();
            }
            else BindSelectedDevice();
        };
        KeyboardDeviceSelector.SelectionChanged += (_, _) =>
        {
            if (_updatingDevices || KeyboardDeviceSelector.SelectedItem is not ComboBoxItem { Tag: string key }) return;
            _keyboardKey = key;
            if (key == "mrt") Console.ShowBuiltInKeyboard();
            else BindSelectedDevice();
        };
        DeviceControlButton.Click += async (_, _) => await ChangeControlAsync();
        FrameRateSelector.ToolTip = WpfStrings.L("软件灯效帧率，修改后自动保存", "Software effect frame rate. Changes are saved automatically.");
        FrameRateSelector.SelectionChanged += (_, _) => ApplyFrameRate();
        Loaded += async (_, _) => await LoadDevicesAsync();
        IsVisibleChanged += async (_, _) => { if (IsVisible) await LoadDevicesAsync(); };
        Unloaded += (_, _) =>
        {
            if (_backend != null) _backend.DevicesChanged -= DevicesChanged;
            TopLapLightingService.DeviceControlChanged -= DevicesChanged;
        };
        Content = Console;
    }

    private async Task LoadDevicesAsync()
    {
        if (_loadingDevices || !IsLoaded || !IsVisible) return;
        _loadingDevices = true;
        try
        {
            var backend = await TopLapLightingService.StartAsync();
            if (_backend != null) _backend.DevicesChanged -= DevicesChanged;
            _backend = backend;
            if (!IsLoaded) return;
            _backend.DevicesChanged += DevicesChanged;
            TopLapLightingService.DeviceControlChanged -= DevicesChanged;
            TopLapLightingService.DeviceControlChanged += DevicesChanged;
            RefreshDevices();
        }
        catch (Exception ex)
        {
            Logger.WriteLine("[tlr] 设备列表读取失败 " + ex.Message);
            RefreshDevices();
            if (TopLapLightingService.SupportsBuiltInKeyboard)
                Console?.ShowUnavailableDevice(WpfStrings.L("灯光组件加载失败，请检查 TopLapRGB 文件夹", "Check the TopLapRGB folder to load lighting components."));
        }
        finally { _loadingDevices = false; }
    }

    private void DevicesChanged() => Dispatcher.BeginInvoke(() => { if (IsLoaded) RefreshDevices(); });

    private void RefreshDevices()
    {
        var devices = _backend?.GetDevices() ?? [];
        TopLapLightingService.RefreshChannelOwnership();
        _updatingDevices = true;
        try
        {
            KeyboardDeviceSelector.Items.Clear();
            AddKeyboard("mrt", BuiltInKeyboardName());
            foreach (var device in devices.Where(item => item.Topic == LightingTopics.Keyboard
                && !TopLapLightingService.IsBuiltInKeyboard(item)))
                AddKeyboard(device.Key, device.Name + (!device.Attached ? WpfStrings.L(" · 未连接", " · Disconnected")
                    : device.Faulted ? WpfStrings.L(" · 连接异常", " · Connection error") : ""));
            if (_keyboardKey == null || !KeyboardDeviceSelector.Items.Cast<ComboBoxItem>()
                .Any(item => item.Tag as string == _keyboardKey))
                _keyboardKey = "mrt";
            KeyboardDeviceSelector.SelectedItem = KeyboardDeviceSelector.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(item => item.Tag as string == _keyboardKey);
        }
        finally { _updatingDevices = false; }
        string signature = WpfBackend.KeyboardKindOverride + "/" + TopLapLightingService.SupportsBuiltInKeyboard
            + "/" + TopLapLightingService.OwnsKeyboard + "|"
            + string.Join('|', devices.Select(item => $"{item.Key}/{item.Topic}/{item.Attached}/{item.Controlled}"));
        if (_deviceSignature != signature)
        {
            _deviceSignature = signature;
            LightingDevicesChanged?.Invoke();
        }
        BindSelectedDevice();
    }

    private void AddKeyboard(string key, string name) => KeyboardDeviceSelector.Items.Add(new ComboBoxItem { Content = name, Tag = key });

    private static string BuiltInKeyboardName()
    {
        string? kind = WpfBackend.KeyboardKindOverride;
        string type = kind switch
        {
            "white" => WpfStrings.L("白光", "White"),
            "single" => WpfStrings.L("单分区 RGB", "Single-zone RGB"),
            "four" => WpfStrings.L("四分区 RGB", "Four-zone RGB"),
            _ when WpfBackend.IsEcWhiteKeyboard || WpfBackend.KeyboardWmiWhite => WpfStrings.L("白光", "White"),
            _ when WpfBackend.MachineIsBaolongda => WpfStrings.L("宝龙达", "Baolongda"),
            _ when WpfBackend.IsFourZoneKeyboard() => WpfStrings.L("四分区 RGB", "Four-zone RGB"),
            _ when TopLapLightingService.SupportsBuiltInKeyboard => WpfStrings.L("单键 RGB", "Per-key RGB"),
            _ when WpfBackend.IsSingleZoneRgbKeyboard() => WpfStrings.L("单分区 RGB", "Single-zone RGB"),
            _ => ""
        };
        string name = WpfStrings.L("内置键盘", "Built-in keyboard");
        return type.Length == 0 ? name : name + " · " + type;
    }

    private void BindSelectedDevice()
    {
        string? topic = Console?.NativeTopic;
        bool keyboard = topic == LightingTopics.Keyboard;
        KeyboardDeviceSelector.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
        bool builtInKeyboard = keyboard && _keyboardKey == "mrt";
        var device = keyboard ? _backend?.GetDevices().FirstOrDefault(item => builtInKeyboard
                ? TopLapLightingService.IsBuiltInKeyboard(item) : item.Key == _keyboardKey)
            : _backend?.GetDevices().FirstOrDefault(item => item.Topic == topic && item.Attached);
        bool useTlr = device is { Controlled: true }
            && (!builtInKeyboard || TopLapLightingService.SupportsBuiltInKeyboard);
        UpdateLightingControlVisibility(useTlr);
        RefreshFrameRate(keyboard && (!builtInKeyboard || TopLapLightingService.SupportsBuiltInKeyboard) ? device : null);
        DeviceControlButton.Visibility = !keyboard && device != null ? Visibility.Visible : Visibility.Collapsed;
        if (device != null) DeviceControlButton.Content = !device.Controlled
            ? WpfStrings.L("由 TLR 接管", "Use TLR control")
            : device.Topic.StartsWith("ExternalLighting/", StringComparison.Ordinal)
                ? WpfStrings.L("停止接管", "Release control") : WpfStrings.L("使用内置控制", "Use built-in control");
        if (builtInKeyboard && !TopLapLightingService.SupportsBuiltInKeyboard) return;
        if (keyboard && device == null)
        {
            Console?.ShowUnavailableDevice(WpfStrings.L("等待键盘连接", "Waiting for keyboard connection"));
            return;
        }
        if (device is { Controlled: true } && _backend != null) Console?.BindRuntime(_backend, device);
    }

    private void RefreshFrameRate(LightingBackendDevice? device)
    {
        _updatingFrameRate = true;
        try
        {
            _frameRateDeviceKey = null;
            FrameRateSelector.Visibility = Visibility.Collapsed;
            FrameRateSelector.Items.Clear();
            if (device is not { Controlled: true } || !device.Attached && !Program.UiAuditMode) return;
            var capabilities = JsonNode.Parse(device.CapabilitiesJson);
            string? primary = capabilities?["Primary"]?.ToString();
            if (string.IsNullOrEmpty(primary) || primary is "None" or "0"
                || capabilities?["NativeEffects"] is JsonObject { Count: > 0 }) return;
            int limit = capabilities?["MaxFps"]?.GetValue<int>() ?? 60;
            int maximum = limit > 0 ? Math.Min(limit, 60) : 60;
            var state = JsonNode.Parse(device.StateJson);
            FrameRateSelector.IsEnabled = state?["ControlSource"]?.GetValue<string>() != "Firmware";
            int current = Math.Clamp(state?["TargetFps"]?.GetValue<int>() ?? 15, 1, maximum);
            foreach (int fps in new[] { 1, 2, 4, 5, 10, 15, 20, 25, 30, 40, 45, 60, maximum, current }
                .Where(value => value <= maximum).Distinct().Order())
            {
                var item = new ComboBoxItem { Content = $"{fps} FPS", Tag = fps };
                FrameRateSelector.Items.Add(item);
                if (fps == current) FrameRateSelector.SelectedItem = item;
            }
            _frameRateDeviceKey = device.Key;
            FrameRateSelector.Visibility = Visibility.Visible;
        }
        finally { _updatingFrameRate = false; }
    }

    private void ApplyFrameRate()
    {
        if (_updatingFrameRate || _frameRateDeviceKey == null
            || FrameRateSelector.SelectedItem is not ComboBoxItem { Tag: int fps }) return;
        var device = _backend?.GetDevices().FirstOrDefault(item => item.Key == _frameRateDeviceKey);
        if (device == null) return;
        var state = JsonNode.Parse(device.StateJson)!.AsObject();
        state["TargetFps"] = fps;
        if (!TopLapLightingService.ApplyDevice(device.Key, state.ToJsonString()))
        {
            Console?.SetStatus(WpfStrings.L("帧率设置失败", "Failed to set frame rate"));
            RefreshFrameRate(device);
            return;
        }
        // 同步编辑器状态，后续灯效调整保留新的帧率。
        var updated = _backend!.GetDevices().FirstOrDefault(item => item.Key == device.Key);
        if (updated != null) Console?.BindRuntime(_backend, updated);
    }

    private async Task ChangeControlAsync()
    {
        var device = _backend?.GetDevices().FirstOrDefault(item => item.Topic == Console?.NativeTopic && item.Attached);
        if (device == null) return;
        DeviceControlButton.IsEnabled = false;
        try
        {
            if (!await TopLapLightingService.SetDeviceControlAsync(device.Key, !device.Controlled))
                Console?.SetStatus(WpfStrings.L("灯光控制切换失败", "Lighting control switch failed"));
            else
            {
                if (device.Controlled) Console?.ShowBuiltInKeyboard();
                RefreshDevices();
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine("[tlr] 灯光控制切换失败 " + ex.Message);
            Console?.SetStatus(WpfStrings.L("灯光控制切换失败", "Lighting control switch failed"));
        }
        finally { DeviceControlButton.IsEnabled = true; }
    }
}
