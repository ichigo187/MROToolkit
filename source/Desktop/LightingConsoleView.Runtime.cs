using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MROToolkit.Contracts;
using MROToolkit.Desktop.Services;
using TopLapRgb.Core;

namespace MROToolkit.Desktop;

public partial class LightingConsoleView
{
    private ILightingBackend? _runtimeBackend;
    private LightingBackendDevice? _runtimeDevice;
    private string? _runtimeSignature;
    private bool _bindingRuntime;
    private JsonObject? _runtimeCapabilities;
    private IReadOnlyList<EffectItem>? _runtimeCatalog;
    private bool RuntimeNative => _runtimeCapabilities?["NativeEffects"] is JsonObject { Count: > 0 };
    private int RuntimeBrightnessSteps => _runtimeCapabilities?["BrightnessSteps"]?.GetValue<int>() ?? 0;
    private int BrightnessLevels => RuntimeBrightnessSteps > 0 ? RuntimeBrightnessSteps : PreviewBrightnessLevels;

    internal void BindRuntime(ILightingBackend backend, LightingBackendDevice device)
    {
        Color[]? previousFrame = _runtimeDevice?.Key == device.Key
            && _runtimeDevice.LayoutJson == device.LayoutJson ? _frame : null;
        ReleasePreviewKey();
        _bindingRuntime = true;
        try
        {
            _runtimeBackend = backend;
            _runtimeDevice = device;
            _runtimeFirmwareActive = JsonNode.Parse(device.StateJson)?["ControlSource"]?.GetValue<string>() == "Firmware";
            _category = "all";
            _runtimeCapabilities = JsonNode.Parse(device.CapabilitiesJson)?.AsObject();
            _runtimeFirmware = JsonNode.Parse(device.FirmwareJson)?.AsObject();
            _runtimeFirmwareCapabilities = JsonNode.Parse(device.FirmwareCapabilitiesJson)?.AsObject();
            _category = RuntimeFirmware ? "firmware" : "all";
            _runtimeCatalog = RuntimeNative
                ? _runtimeCapabilities!["NativeEffects"]!.AsObject().Select(pair =>
                {
                    var item = Catalog.First(entry => entry.Id == DisplayEffect(pair.Key));
                    return item with { Name = pair.Value!.GetValue<string>(), Desc = "" };
                }).ToArray()
                : _runtimeCapabilities?["SupportedEffects"] is JsonArray supported
                    ? Catalog.Where(item => supported.Any(id => id?.GetValue<string>() == item.Id)).ToArray() : null;
            _device = DeviceKindForTopic(device.Topic);
            TopLapLightingService.DeviceStateApplied -= OnRuntimeStateApplied;
            TopLapLightingService.DeviceStateApplied += OnRuntimeStateApplied;
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var layout = JsonSerializer.Deserialize<KeyboardLayoutDefinition>(device.LayoutJson, options)!;
            KeyboardLayoutLibrary.RegisterRuntime(layout);
            _layoutId = layout.Id;
            Preview.KeyboardLayoutId = layout.Id;
            Preview.SingleZone = false;
            _whitePreview = null;
            _baolongdaPreview = false;
            Preview.IsHitTestVisible = true;
            PreviewBadge.Text = "TopLapRGB";
            bool reusePage = _nativeChannels != null;
            ConsoleHeading.Visibility = DeviceNavigationCard.Visibility = reusePage ? Visibility.Visible : Visibility.Collapsed;
            NativeEditorHost.Visibility = Visibility.Collapsed;
            EditorColumns.Visibility = LayersCard.Visibility = PreviewActions.Visibility = Visibility.Visible;
            LayoutPickerPanel.Visibility = Visibility.Collapsed;
            LayoutLabel.Visibility = KeyboardLayoutSelector.Visibility = Visibility.Collapsed;
            ApplyButton.Content = L("应用", "Apply");
            PageSubtitle.Text = L("设置自动应用并保存", "Changes are applied and saved automatically");
            JsonObject state = JsonNode.Parse(device.StateJson)!.AsObject();
            CurrentState.PowerOn = state["Enabled"]?.GetValue<bool>() ?? false;
            CurrentState.Brightness = (int)Math.Round((state["Brightness"]?.GetValue<double>() ?? 1) * 100);
            CurrentState.Layers.Clear();
            foreach (JsonNode? node in state["Layers"]?.AsArray() ?? [])
            {
                if (node is not JsonObject layerState) continue;
                string effect = layerState["Effect"]?.GetValue<string>() ?? "static-solid";
                if (RuntimeNative) effect = DisplayEffect(effect);
                if (RuntimeNative && _runtimeCatalog is { Count: > 0 } availableEffects
                    && !availableEffects.Any(item => item.Id == effect)) effect = availableEffects[0].Id;
                if (!Catalog.Any(item => item.Id == effect)) continue;
                var layer = new PreviewLayer(effect)
                {
                    Enabled = layerState["Visible"]?.GetValue<bool>() ?? true,
                    Opacity = (layerState["Opacity"]?.GetValue<double>() ?? 1) * 100,
                    Blend = Enum.TryParse(layerState["Blend"]?.GetValue<string>(), out BlendMode blend) ? blend : BlendMode.Normal,
                    LumaKey = layerState["LumaKey"]?.GetValue<bool>() ?? false,
                    Mask = layerState["Mask"] is JsonArray mask ? mask.Select(item => item!.GetValue<int>()).ToHashSet() : null
                };
                if (layerState["Params"] is JsonObject parameters)
                    foreach (var parameter in parameters) layer.Parameters[parameter.Key] = parameter.Value!.GetValue<string>();
                if (layerState["KeyColors"] is JsonObject colors)
                    foreach (var color in colors)
                        if (int.TryParse(color.Key, out int index)) layer.Painted[index] = color.Value!.GetValue<string>();
                CurrentState.Layers.Add(layer);
            }
            if (CurrentState.Layers.Count == 0) CurrentState.Layers.Add(new PreviewLayer("static-solid"));
            CurrentState.Selected = CurrentState.Layers[0];
            SelectDevice(_device);
            LayoutPickerPanel.Visibility = Visibility.Collapsed;
            _runtimeSignature = RuntimeFirmware ? device.StateJson : SerializeRuntimeState();
            KeyboardPreviewCard.Visibility = _device == LightingDeviceKind.Keyboard ? Visibility.Visible : Visibility.Collapsed;
            EffectColumn.Visibility = Visibility.Visible;
            LayersCard.Visibility = _device == LightingDeviceKind.Keyboard && !RuntimeNative
                && _runtimeCapabilities?["SupportsLayers"]?.GetValue<bool>() != false ? Visibility.Visible : Visibility.Collapsed;
            BlendSection.Visibility = _device == LightingDeviceKind.Keyboard && !RuntimeNative
                ? Visibility.Visible : Visibility.Collapsed;
            if (previousFrame?.Length == _frame.Length) Array.Copy(previousFrame, _frame, _frame.Length);
            if (RuntimeFirmware) Array.Clear(_frame);
            Preview.SetFrame(_frame);
            UpdateConsoleLayout();
            DeviceStatus.Text = device.Name;
            RefreshFirmwareControls();
            UpdateConnectionHeader();
        }
        finally { _bindingRuntime = false; }
        RefreshRuntimeVisibility();
        UpdateRuntimeFrame();
    }

    internal void ShowBuiltInKeyboard() => RefreshNativeChannel();

    private void UpdateConnectionHeader()
    {
        if (_runtimeDevice is not { } device) return;
        bool connected = device.Attached && !device.Faulted;
        PreviewTitle.Text = connected ? L("已连接", "Connected")
            : device.Faulted ? L("连接异常", "Connection error") : L("未连接", "Disconnected");
        PreviewSubtitle.Text = "";
        ConnectionDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, connected ? "AccentBrush" : "MutedBrush");
        ReconnectButton.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
        ReconnectButton.Content = L("重新连接", "Reconnect");
    }

    private void ReconnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_runtimeDevice == null || _runtimeBackend == null) return;
        if (!_runtimeBackend.RequestReconnect(_runtimeDevice.Key))
        {
            SetStatus(L("连接请求失败，请检查设备连接", "Connection request failed. Check the device connection."));
            return;
        }
        // 连接过程由运行时处理，允许失败后再次重试。
        SetStatus(L("已请求重新连接", "Reconnection requested"));
    }

    internal void ShowUnavailableDevice(string message)
    {
        DetachRuntime();
        _statusTimer.Stop();
        KeyboardPreviewCard.Visibility = EffectColumn.Visibility = EditorColumns.Visibility = LayersCard.Visibility = Visibility.Collapsed;
        NativeEditorHost.Visibility = PreviewActions.Visibility = Visibility.Collapsed;
        Grid.SetColumnSpan(ControlCard, 3);
        Grid.SetRow(ControlCard, 0);
        StatusText.Text = message;
        StatusText.Visibility = Visibility.Visible;
        _animationTimer.Stop();
    }

    private static string DisplayEffect(string id) => id switch
    {
        "static" => "static-solid", "color-cycle" => "rainbow", _ => id
    };

    private static LightingDeviceKind DeviceKindForTopic(string? topic) => topic switch
    {
        LightingTopics.Logo => LightingDeviceKind.Logo,
        LightingTopics.Hinge => LightingDeviceKind.Hinge,
        LightingTopics.Sync => LightingDeviceKind.Sync,
        LightingTopics.Keyboard => LightingDeviceKind.Keyboard,
        _ => LightingDeviceKind.Lightbar
    };

    private static string NativeEffect(string id) => id switch
    {
        "static-solid" => "static", "rainbow" => "color-cycle", _ => id
    };

    private IReadOnlyList<ParamDef> NativeParameterSchema()
    {
        var support = _runtimeCapabilities?["EffectParams"]?[NativeEffect(CurrentLayer.Effect.Id)];
        var result = new List<ParamDef>();
        if (support?["Color"]?.GetValue<string>() != "none")
            result.Add(new("color", "主色", ParamKind.Color, "色彩", "#ffffff"));
        if (support?["Speed"]?.GetValue<bool>() != false)
            result.Add(new("speed", "速度", ParamKind.Slider, "动态", "0.5", 0, 1, 0.01));
        return result;
    }

    private void DetachRuntime()
    {
        if (_runtimeBackend == null) return;
        ReleasePreviewKey();
        TopLapLightingService.SetPreviewVisible(this, false);
        TopLapLightingService.DeviceStateApplied -= OnRuntimeStateApplied;
        _runtimeBackend = null;
        _runtimeDevice = null;
        _runtimeSignature = null;
        _runtimeCapabilities = null;
        _runtimeCatalog = null;
        _runtimeFirmware = null;
        _runtimeFirmwareActive = false;
        _runtimeFirmwareCapabilities = null;
        LayersCard.IsEnabled = BlendSection.IsEnabled = true;
        ResetButton.IsEnabled = ApplyButton.IsEnabled = PowerSwitch.IsEnabled = true;
        ReconnectButton.Visibility = Visibility.Collapsed;
        ConnectionDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentBrush");
    }

    private string SerializeRuntimeState()
    {
        var state = JsonNode.Parse(_runtimeDevice!.StateJson)!.AsObject();
        state["Enabled"] = CurrentState.PowerOn;
        state["Brightness"] = CurrentState.Brightness / 100.0;
        state["ControlSource"] = RuntimeNative ? "Native" : "Software";
        state["Layers"] = JsonSerializer.SerializeToNode((RuntimeNative ? CurrentState.Layers.Take(1) : CurrentState.Layers).Select((layer, index) => new
        {
            Id = "mrt-" + index, Effect = RuntimeNative ? NativeEffect(layer.Effect.Id) : layer.Effect.Id, Visible = layer.Enabled,
            Blend = layer.Blend.ToString(), Opacity = layer.Opacity / 100, layer.LumaKey,
            Params = RuntimeNative ? new Dictionary<string, string>
            {
                ["colorMode"] = "single", ["color"] = layer.Parameters.GetValueOrDefault("color", "#ffffff"),
                ["speed"] = layer.Parameters.GetValueOrDefault("speed", "0.5")
            } : layer.Parameters,
            Mask = RuntimeNative ? null : layer.Mask?.Order().ToArray(), KeyColors = RuntimeNative ? null : layer.Painted
        }));
        return state.ToJsonString();
    }

    private bool SubmitRuntimeState()
    {
        if (_bindingRuntime || _runtimeDevice == null || RuntimeFirmware) return false;
        string state = SerializeRuntimeState();
        if (state == _runtimeSignature) return true;
        try
        {
            if (!TopLapLightingService.ApplyDevice(_runtimeDevice.Key, state))
            {
                SetStatus(L("灯光设置应用失败", "Lighting settings could not be applied"));
                return false;
            }
            _runtimeSignature = state;
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("[tlr] 参数应用失败 " + ex.Message);
            SetStatus(L("灯光设置应用失败", "Lighting settings could not be applied"));
            return false;
        }
    }

    private void UpdateRuntimeFrame()
    {
        if (_runtimeDevice == null || _runtimeBackend == null) return;
        byte[]? frame = _runtimeBackend.GetFrame(_runtimeDevice.Key);
        if (RuntimeFirmware)
        {
            PreviewState.Text = L("内置灯效 · 无实时预览", "Built-in effect · preview unavailable");
            return;
        }
        if (frame != null && frame.Length == _frame.Length * 3)
        {
            for (int i = 0; i < _frame.Length; i++) _frame[i] = Color.FromRgb(frame[i * 3], frame[i * 3 + 1], frame[i * 3 + 2]);
            Preview.SetFrame(_frame);
        }
        PreviewState.Text = CurrentState.PowerOn
            ? frame == null ? L("等待预览帧", "Waiting for preview frame")
                : frame.Length != _frame.Length * 3 ? L("预览帧与键盘布局不匹配", "Preview frame does not match keyboard layout")
                : L($"实时预览 · {CurrentState.Layers.Count} 层", $"Live preview · {CurrentState.Layers.Count} layers")
            : L("灯光已关闭", "Light off");
        UpdateAnimationState();
    }

    private void RefreshRuntimeVisibility()
    {
        TopLapLightingService.DeviceStateApplied -= OnRuntimeStateApplied;
        if (IsLoaded) TopLapLightingService.DeviceStateApplied += OnRuntimeStateApplied;
        TopLapLightingService.SetPreviewVisible(this, IsLoaded && IsVisible);
        UpdateAnimationState();
    }

    private void OnRuntimeStateApplied(string key, string json)
    {
        if (_runtimeDevice?.Key != key) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_runtimeSignature == json || _runtimeBackend == null || _runtimeDevice?.Key != key) return;
            BindRuntime(_runtimeBackend, _runtimeDevice with { StateJson = json });
        });
    }
}
