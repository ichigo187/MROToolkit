using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MROToolkit.Desktop.Resources;
using MROToolkit.Desktop.Services;
using TopLapRgb.Core;

namespace MROToolkit.Desktop;

/// <summary>灯光控制台，统一呈现内置通道、TLR 设备及灯效预览。</summary>
public partial class LightingConsoleView : UserControl
{
    private System.Windows.Controls.Primitives.Popup? _lightingConfigPopup;
    private Border? _lightingConfigBody;

    internal void CloseLightingConfig()
    {
        if (_lightingConfigPopup != null) _lightingConfigPopup.IsOpen = false;
    }

    internal void ToggleLightingConfig(FrameworkElement anchor)
    {
        if (_runtimeBackend == null || _runtimeDevice is not { Controlled: true }) return;
        if (_lightingConfigPopup?.IsOpen == true)
        {
            CloseLightingConfig();
            return;
        }
        try { BuildLightingConfigPopup(); }
        catch (Exception ex) { SetStatus(L("灯光配置读取失败", "Failed to read lighting settings") + " · " + ex.Message); return; }
        _lightingConfigPopup!.PlacementTarget = anchor;
        _lightingConfigPopup!.IsOpen = !_lightingConfigPopup.IsOpen;
    }

    private void BuildLightingConfigPopup()
    {
        var state = JsonNode.Parse(_runtimeBackend!.GetGlobalState())?.AsObject()
            ?? throw new InvalidDataException(L("灯光配置不可用", "Lighting settings unavailable"));
        T Read<T>(string key, T fallback) => state[key] == null ? fallback : state[key]!.GetValue<T>();
        var body = new StackPanel { Width = 300, Margin = new Thickness(14) };
        body.Children.Add(new TextBlock { Text = L("全局", "Global"), FontWeight = FontWeights.SemiBold });
        AddChoiceRow(body, "", [(L("运行", "Run"), "Active"), (L("暂停", "Pause"), "Idle")],
            Read("Lifecycle", "Active"), value => UpdateGlobalConfig(new { Lifecycle = value }));
        AddConfigSlider(body, L("全局亮度", "Global brightness"), 0, 100, Read("MasterBrightness", 100),
            value => UpdateGlobalConfig(new { MasterBrightness = (int)value }), value => $"{value:0}%", 1);
        AddConfigSlider(body, L("全局速度", "Global speed"), 0.1, 2, Read("GlobalSpeedScale", 1.0),
            value => UpdateGlobalConfig(new { GlobalSpeedScale = value }), value => $"{value:0.00}x", 0.05);
        var idleDetails = new StackPanel { Visibility = Read("IdleTimeoutSeconds", 0) > 0 ? Visibility.Visible : Visibility.Collapsed };
        AddDurationChoices(body, L("自动超时", "Auto timeout"), "IdleTimeoutSeconds", Read("IdleTimeoutSeconds", 0), true, seconds =>
        {
            idleDetails.Visibility = seconds > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateGlobalConfig(new { IdleTimeoutSeconds = seconds });
        });
        body.Children.Add(idleDetails);
        var ecoLimits = new StackPanel { Visibility = Read("IdleAction", "eco") == "eco" ? Visibility.Visible : Visibility.Collapsed };
        AddChoiceRow(idleDetails, L("超时行为", "Timeout action"), [(L("省电", "Eco"), "eco"), (L("熄灯", "Off"), "off")], Read("IdleAction", "eco"), value =>
        {
            ecoLimits.Visibility = value == "eco" ? Visibility.Visible : Visibility.Collapsed;
            UpdateGlobalConfig(new { IdleAction = value });
        });
        idleDetails.Children.Add(ecoLimits);
        AddConfigSlider(ecoLimits, L("省电帧率", "Eco FPS"), 1, 30, Read("IdleEcoMaxFps", 8),
            value => UpdateGlobalConfig(new { IdleEcoMaxFps = (int)value }), value => $"{value:0}", 1);
        AddConfigSlider(ecoLimits, L("省电亮度", "Eco brightness"), 5, 100, Read("IdleEcoBrightnessCap", 0.30) * 100,
            value => UpdateGlobalConfig(new { IdleEcoBrightnessCap = value / 100 }), value => $"{value:0}%", 1);
        AddConfigSlider(ecoLimits, L("省电速度", "Eco speed"), 0.2, 1.5, Read("IdleEcoSpeedScale", 0.8),
            value => UpdateGlobalConfig(new { IdleEcoSpeedScale = value }), value => $"{value:0.00}x", 0.05);
        AddDurationChoices(idleDetails, L("熄灯渐暗", "Fade out"), "IdleFadeSeconds", Read("IdleFadeSeconds", 2), false,
            seconds => UpdateGlobalConfig(new { IdleFadeSeconds = seconds }));
        AddDurationChoices(idleDetails, L("唤醒渐亮", "Fade in"), "WakeFadeSeconds", Read("WakeFadeSeconds", 2), false,
            seconds => UpdateGlobalConfig(new { WakeFadeSeconds = seconds }));
        var batteryLimits = new StackPanel { Visibility = Read("DcPolicy", "PowerSave") == "PowerSave" ? Visibility.Visible : Visibility.Collapsed };
        AddChoiceRow(body, L("电池策略", "Battery policy"), [(L("正常", "Normal"), "Normal"), (L("省电", "Power save"), "PowerSave"), (L("关闭", "Off"), "Off")], Read("DcPolicy", "PowerSave"), value =>
        {
            batteryLimits.Visibility = value == "PowerSave" ? Visibility.Visible : Visibility.Collapsed;
            UpdateGlobalConfig(new { DcPolicy = value });
        });
        body.Children.Add(batteryLimits);
        AddConfigSlider(batteryLimits, L("电池帧率", "Battery FPS"), 1, 30, Read("DcMaxFps", 8),
            value => UpdateGlobalConfig(new { DcMaxFps = (int)value }), value => $"{value:0}", 1);
        AddConfigSlider(batteryLimits, L("亮度上限", "Brightness cap"), 0, 100, Read("DcBrightnessCap", 0.30) * 100,
            value => UpdateGlobalConfig(new { DcBrightnessCap = value / 100 }), value => $"{value:0}%", 1);
        AddConfigSlider(batteryLimits, L("速度倍率", "Speed scale"), 0.1, 2, Read("DcSpeedScale", 0.8),
            value => UpdateGlobalConfig(new { DcSpeedScale = value }), value => $"{value:0.00}x", 0.05);
        var status = new TextBlock { Text = L("系统状态规则", "System status rules"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) }; body.Children.Add(status);
        var lowBattery = new CheckBox { Content = L("电量低于 20% 时使用呼吸效果", "Breathing effect below 20% battery"), Margin = new Thickness(0, 4, 0, 4) };
        lowBattery.IsChecked = state["SystemRules"]?.AsArray().Any(rule => rule?["Id"]?.GetValue<string>() == "battery-low" && rule?["Enabled"]?.GetValue<bool>() == true) == true;
        lowBattery.Click += (_, _) => UpdateSystemRule(lowBattery.IsChecked == true); body.Children.Add(lowBattery);
        var canvas = new Button { Content = L("多设备画布", "Multi-device canvas"), Style = (Style)FindResource("FlatButton"), Margin = new Thickness(0, 8, 0, 0) };
        canvas.Click += (_, _) => ShowCanvasStatus(); body.Children.Add(canvas);
        var packTitle = new TextBlock { Text = L("效果包", "Effect packs"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) }; body.Children.Add(packTitle);
        var packButtons = new StackPanel { Orientation = Orientation.Horizontal };
        var export = new Button { Content = L("导出", "Export"), Style = (Style)FindResource("FlatButton"), Margin = new Thickness(0, 0, 6, 0) };
        var import = new Button { Content = L("导入", "Import"), Style = (Style)FindResource("FlatButton") };
        export.Click += (_, _) => ExportPack(); import.Click += (_, _) => ImportPack(); packButtons.Children.Add(export); packButtons.Children.Add(import); body.Children.Add(packButtons);
        var scroll = new ScrollViewer { Content = body, MaxHeight = Math.Min(700, SystemParameters.WorkArea.Height - 100), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _lightingConfigBody = new Border { Child = scroll, Background = (Brush)FindResource("PopupBrush"), BorderBrush = (Brush)FindResource("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.24 } };
        _lightingConfigPopup = new Popup { Child = _lightingConfigBody, PlacementTarget = this, Placement = PlacementMode.Bottom, VerticalOffset = 6, StaysOpen = false, AllowsTransparency = true };
    }

    private void AddChoiceRow(Panel parent, string title, (string Text, string Value)[] choices, string selected, Action<string> changed)
    {
        if (!string.IsNullOrEmpty(title)) parent.Children.Add(new TextBlock { Text = title, Margin = new Thickness(0, 10, 0, 4) });
        var row = new ListBox { Style = (Style)FindResource("InlineChoices"), Tag = choices.Length };
        foreach (var choice in choices)
        {
            var item = new ListBoxItem { Content = choice.Text, Tag = choice.Value };
            row.Items.Add(item);
            if (choice.Value == selected) row.SelectedItem = item;
        }
        row.SelectionChanged += (_, _) => { if (row.SelectedItem is ListBoxItem { Tag: string value }) changed(value); };
        parent.Children.Add(row);
    }

    private void AddDurationChoices(Panel parent, string title, string key, int seconds, bool timeout, Action<int> changed)
    {
        int[] presets = timeout ? [0, 10, 180] : [0, 2, 5];
        bool custom = !presets.Contains(seconds) || AppConfig.Is("tlr_quick_custom_" + key);
        var customPanel = new StackPanel { Visibility = custom ? Visibility.Visible : Visibility.Collapsed };
        int customSeconds = Math.Clamp(seconds, 1, timeout ? 3600 : 60);
        AddChoiceRow(parent, title,
            [(timeout ? L("从不", "Never") : L("关闭", "Off"), "0"),
             (timeout ? "10s" : "2s", presets[1].ToString()),
             (timeout ? "3m" : "5s", presets[2].ToString()), (L("自定义", "Custom"), "custom")],
            custom ? "custom" : seconds.ToString(), value =>
            {
                bool useCustom = value == "custom";
                customPanel.Visibility = useCustom ? Visibility.Visible : Visibility.Collapsed;
                AppConfig.Set("tlr_quick_custom_" + key, useCustom ? 1 : 0);
                AppConfig.Flush();
                changed(useCustom ? customSeconds : int.Parse(value));
            });
        double initial = timeout ? (customSeconds < 60 ? customSeconds - 1 : 58 + Math.Round(customSeconds / 60.0)) : customSeconds;
        int ToSeconds(double value) => timeout ? (value < 59 ? (int)value + 1 : ((int)value - 58) * 60) : (int)value;
        AddConfigSlider(customPanel, L("自定义时长", "Custom duration"), timeout ? 0 : 1, timeout ? 118 : 60, initial,
            value => { customSeconds = ToSeconds(value); changed(customSeconds); }, value => $"{ToSeconds(value)}s", 1);
        parent.Children.Add(customPanel);
    }

    private void UpdateSystemRule(bool enabled)
    {
        if (_runtimeBackend == null) return;
        try
        {
            var state = JsonNode.Parse(_runtimeBackend.GetGlobalState())!.AsObject();
            var rules = state["SystemRules"]?.DeepClone().AsArray() ?? [];
            var rule = rules.OfType<JsonObject>().FirstOrDefault(item => item["Id"]?.GetValue<string>() == "battery-low");
            if (rule == null)
            {
                rule = new JsonObject { ["Id"] = "battery-low", ["Metric"] = "battery", ["Operator"] = "lt", ["Threshold"] = 20.0, ["DurationSeconds"] = 3, ["EffectId"] = "breathing" };
                rules.Add(rule);
            }
            rule["Enabled"] = enabled;
            UpdateGlobalConfig(new { SystemRules = rules });
        }
        catch (Exception ex) { SetStatus(ex.Message); }
    }

    private string? CurrentPackDevice() => _runtimeDevice?.Key ?? TopLapLightingService.Devices.FirstOrDefault(item => item.Topic == LightingTopics.Keyboard && item.Attached)?.Key;

    private void ExportPack()
    {
        string? key = CurrentPackDevice(); if (key == null) return;
        try
        {
            var dialog = new SaveFileDialog { Filter = "TopLapRGB 效果包 (*.json)|*.json", FileName = "灯效包.json" };
            if (dialog.ShowDialog() == true) File.WriteAllText(dialog.FileName, TopLapLightingService.ExportEffectPack(key, Path.GetFileNameWithoutExtension(dialog.FileName)));
        }
        catch (Exception ex) { SetStatus(ex.Message); }
    }

    private void ImportPack()
    {
        string? key = CurrentPackDevice(); if (key == null) return;
        try
        {
            var dialog = new OpenFileDialog { Filter = "TopLapRGB 效果包 (*.json)|*.json" };
            if (dialog.ShowDialog() == true) { string json = File.ReadAllText(dialog.FileName); TopLapLightingService.ValidateEffectPack(json); if (!TopLapLightingService.ImportEffectPack(key, json)) throw new InvalidOperationException(L("效果包应用失败", "Failed to apply effect pack")); SetStatus(L("效果包已应用", "Effect pack applied")); }
        }
        catch (Exception ex) { SetStatus(ex.Message); }
    }

    private void ShowCanvasStatus()
    {
        int count = TopLapLightingService.Devices.Count(item => item.Topic == LightingTopics.Keyboard && item.Attached);
        if (count < 2) { SetStatus(L($"已发现 {count} 个键盘设备，连接两个设备后可组成画布", $"{count} keyboard device(s) found. Connect two devices to use the canvas.")); return; }
        var devices = TopLapLightingService.Devices.Where(item => item.Topic == LightingTopics.Keyboard && item.Attached).ToArray();
        var popup = new Window { Owner = Window.GetWindow(this), Title = L("多设备画布", "Multi-device canvas"), Width = 520, Height = 360, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        if (_runtimeBackend == null) return;
        try { popup.Content = BuildCanvasControls(_runtimeBackend, devices); popup.ShowDialog(); }
        catch (Exception ex) { SetStatus(ex.Message); }
    }

    private Panel BuildCanvasControls(ILightingBackend backend, LightingBackendDevice[] devices)
    {
        var global = JsonNode.Parse(backend.GetGlobalState())!.AsObject();
        int selected = Array.FindIndex(devices, item => item.Key == global["PrimaryDeviceKey"]?.GetValue<string>());
        if (selected < 0) selected = 0;
        var panel = new StackPanel { Margin = new Thickness(18) };
        var primary = new ComboBox { Style = (Style)FindResource("RoundCombo"), ItemsSource = devices.Select(item => item.Name).ToArray(), SelectedIndex = selected, Margin = new Thickness(0, 0, 0, 12) };
        var modes = new Dictionary<string, ComboBox>();
        bool refreshing = false;
        bool SetSync(string key, bool linked)
        {
            var current = backend.GetDevices().FirstOrDefault(item => item.Key == key);
            if (current == null) return false;
            var state = JsonNode.Parse(current.StateJson)!.AsObject();
            state["SyncMode"] = linked ? "linked" : "independent";
            return backend.ApplyDevice(key, state.ToJsonString());
        }
        void RefreshModes()
        {
            refreshing = true;
            try
            {
                string primaryKey = devices[primary.SelectedIndex].Key;
                foreach (var device in devices)
                {
                    bool isPrimary = device.Key == primaryKey;
                    var current = backend.GetDevices().FirstOrDefault(item => item.Key == device.Key);
                    string? sync = JsonNode.Parse(current?.StateJson ?? "{}")?["SyncMode"]?.GetValue<string>();
                    modes[device.Key].IsEnabled = !isPrimary;
                    modes[device.Key].SelectedIndex = !isPrimary && sync is "linked" or "follow" ? 1 : 0;
                }
            }
            finally { refreshing = false; }
        }
        panel.Children.Add(new TextBlock { Text = L("主控设备", "Primary device"), Margin = new Thickness(0, 0, 0, 4) }); panel.Children.Add(primary);
        foreach (var device in devices)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
            row.Children.Add(new TextBlock { Text = device.Name, Width = 180, VerticalAlignment = VerticalAlignment.Center });
            var mode = new ComboBox { Style = (Style)FindResource("RoundCombo"), Width = 140, ItemsSource = new[] { L("独立", "Independent"), L("跟随主控", "Follow primary") } };
            modes.Add(device.Key, mode);
            mode.SelectionChanged += (_, _) =>
            {
                if (refreshing) return;
                try
                {
                    if (!SetSync(device.Key, device.Key != devices[primary.SelectedIndex].Key && mode.SelectedIndex == 1))
                        SetStatus(L("设备联动设置失败", "Failed to update device synchronization"));
                    RefreshModes();
                }
                catch (Exception ex) { SetStatus(ex.Message); }
            };
            row.Children.Add(mode); panel.Children.Add(row);
        }
        RefreshModes();
        primary.SelectionChanged += (_, _) =>
        {
            if (primary.SelectedIndex < 0) return;
            try
            {
                string key = devices[primary.SelectedIndex].Key;
                if (!backend.UpdateGlobalState(JsonSerializer.Serialize(new { PrimaryDeviceKey = key })))
                {
                    refreshing = true;
                    primary.SelectedIndex = selected;
                    refreshing = false;
                    SetStatus(L("主控设备设置失败", "Failed to update primary device"));
                    return;
                }
                selected = primary.SelectedIndex;
                if (!SetSync(key, false)) SetStatus(L("设备联动设置失败", "Failed to update device synchronization"));
                RefreshModes();
            }
            catch (Exception ex) { SetStatus(ex.Message); }
        };
        return panel;
    }

    private void AddConfigSlider(Panel parent, string label, double min, double max, double initial, Action<double> changed,
        Func<double, string>? format = null, double step = 0.05)
    {
        var row = new Grid { Margin = new Thickness(0, 10, 0, 0) }; row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        format ??= value => value.ToString("0.##");
        var slider = new Slider { Style = (Style)FindResource("RoundSlider"), Minimum = min, Maximum = max, Value = initial, TickFrequency = step, IsSnapToTickEnabled = true, Margin = new Thickness(6, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(slider, 1); row.Children.Add(slider);
        var value = new TextBlock { Text = format(slider.Value), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right }; Grid.SetColumn(value, 2); row.Children.Add(value);
        slider.ValueChanged += (_, _) => { value.Text = format(slider.Value); changed(slider.Value); }; parent.Children.Add(row);
    }

    private void UpdateGlobalConfig(object patch)
    {
        if (_runtimeBackend == null) return;
        try
        {
            if (!_runtimeBackend.UpdateGlobalState(JsonSerializer.Serialize(patch)))
                SetStatus(L("灯光设置保存失败", "Failed to save lighting settings"));
        }
        catch (Exception ex) { SetStatus(ex.Message); }
    }
    private sealed record EffectItem(string Id, string Name, string Desc, string Group, string Icon, string[] Palette);

    private sealed class PreviewLayer
    {
        public PreviewLayer(string effectId)
        {
            Effect = effectId.StartsWith("single-", StringComparison.Ordinal)
                ? new SingleZonePreviewEffect(effectId) : EffectCatalog.Create(effectId);
            foreach (ParamDef parameter in Effect.Schema) Parameters[parameter.Key] = parameter.Default;
        }

        public LightEffect Effect { get; }
        public Dictionary<string, string> Parameters { get; } = new();
        public Dictionary<int, string> Painted { get; } = new();
        public HashSet<int>? Mask { get; set; }
        public bool Enabled { get; set; } = true;
        public BlendMode Blend { get; set; }
        public double Opacity { get; set; } = 100;
        public bool LumaKey { get; set; }
        public bool Dirty { get; set; } = true;
        public RgbColor[] Frame { get; set; } = [];
    }

    private sealed class DeviceState
    {
        public DeviceState(string effectId)
        {
            Layers.Add(new PreviewLayer(effectId));
            Selected = Layers[0];
        }

        public List<PreviewLayer> Layers { get; } = [];
        public PreviewLayer Selected { get; set; }
        public int Brightness { get; set; } = 72;
        public bool PowerOn { get; set; } = true;
    }

    private static readonly IReadOnlyList<EffectItem> Catalog =
    [
        new("static-solid", "单色", "整盘单色常亮", "static", "static-solid", ["#9bc0c9", "#6f8fd8"]),
        new("static-gradient", "渐变", "静态双色或多色渐变", "static", "static-gradient", ["#ff7a1a", "#ffd23f", "#38d996", "#4aa8ff"]),
        new("static-zone", "区域", "按内置分区调色盘着色", "static", "static-zone", ["#ff7a1a", "#ffd23f", "#38d996", "#4aa8ff"]),
        new("breathing", "呼吸", "亮度平缓起伏，像呼吸一样", "dynamic", "breathing", ["#7fa8c9", "#c4d7e8"]),
        new("rainbow", "彩虹", "高饱和光谱循环流动", "dynamic", "rainbow", ["#ff6b6b", "#ffd23f", "#38d996", "#4aa8ff", "#b14dff"]),
        new("flow", "流光", "缓慢流动的有机云雾色带", "dynamic", "flow", ["#22ffb0", "#2f7bff", "#b14dff"]),
        new("wave", "波浪", "规则波浪光带按方向推进", "dynamic", "wave", ["#ff7a1a", "#12204a", "#c9a0dc"]),
        new("vortex", "旋涡", "绕中心旋转的螺旋光带", "dynamic", "vortex", ["#00e5ff", "#12204a", "#b8d4c8"]),
        new("scan", "扫描", "连续软边光束扫过键盘", "dynamic", "scan", ["#00e5ff", "#6f8fd8", "#c9a0dc"]),
        new("marquee", "跑马", "按行或外框逐格顺序点亮", "dynamic", "marquee", ["#ffd23f", "#ff7a1a"]),
        new("rain", "落雨", "自上而下的雨滴光点与溅落", "dynamic", "rain", ["#4aa8ff", "#9fe8ff"]),
        new("sparkle", "星尘", "随机闪烁的星点与萤火", "dynamic", "sparkle", ["#ffffff", "#9fe8ff"]),
        new("fire", "火焰", "自下而上的火焰渐变", "dynamic", "fire", ["#ff4d00", "#ffb300", "#fff1a8"]),
        new("lightning", "闪电", "随机劈落的闪电与云闪", "dynamic", "lightning", ["#9fe8ff", "#3b6bff"]),
        new("reactive-key", "单键", "按下哪颗键就亮起哪颗", "interactive", "reactive-key", ["#33c8ff", "#ff2d92"]),
        new("reactive-zone", "分区响应", "按键点亮邻近区域或分区", "interactive", "reactive-zone", ["#33c8ff", "#9fe8ff"]),
        new("ripple", "涟漪", "从按键向外扩散的水波纹", "interactive", "ripple", ["#00e5ff", "#9bc0c9"]),
        new("beam", "光束", "从触发键射出一维光束", "interactive", "beam", ["#00e5ff", "#ff2d92"]),
        new("heatmap", "热力图", "按按键热度分布着色", "interactive", "heatmap", ["#10204a", "#1e78ff", "#ffd23f", "#ff3b1f"]),
        new("audio-viz", "音频律动", "随音频节拍跳动的频谱", "linked", "audio-viz", ["#00e5ff", "#ff2d7a"]),
        new("screen-ambient", "屏幕氛围", "映射屏幕色彩的环境光", "linked", "screen-ambient", ["#6ea8a1", "#6f8fd8", "#a88ec9"]),
        new("custom-paint", "自由涂色", "自由涂色并叠放在其他灯效上", "custom", "custom-paint", ["#ff6a1a", "#ffd23f", "#38d996", "#4aa8ff"])
    ];

    private static readonly HashSet<string> NonPerKeyAllowed = new(StringComparer.Ordinal)
    {
        "static-solid", "static-gradient", "breathing", "rainbow", "flow", "wave", "screen-ambient", "audio-viz"
    };

    private static readonly HashSet<string> SingleZoneAllowed = new(StringComparer.Ordinal)
    {
        "static-solid", "single-breathing", "single-rainbow", "single-manual"
    };

    private static readonly IReadOnlyList<EffectItem> SingleZoneCatalog =
    [
        Catalog[0],
        new("single-breathing", "呼吸", "白、红、绿、蓝四色呼吸", "dynamic", "breathing", ["#FFFFFF", "#FF0000", "#00FF00", "#0000FF"]),
        new("single-rainbow", "彩虹", "整盘颜色自动循环", "dynamic", "rainbow", ["#FF0000", "#00FF00", "#0000FF"]),
        new("single-manual", "轮播", "按六个颜色与间隔依次轮播", "dynamic", "rainbow", ["#FF0000", "#00FF00", "#0000FF"])
    ];

    private IReadOnlyList<EffectItem> CurrentCatalog => _device switch
    {
        _ when _runtimeCatalog != null => _runtimeCatalog,
        LightingDeviceKind.Keyboard when _baolongdaPreview => SingleZoneCatalog.Where(item => item.Id is "static-solid" or "single-rainbow").ToArray(),
        LightingDeviceKind.Keyboard when Preview.SingleZone => SingleZoneCatalog,
        LightingDeviceKind.Hinge => AuxiliaryCatalog(Services.LightingCatalog.HingeEffects),
        LightingDeviceKind.Sync => AuxiliaryCatalog(Services.LightingCatalog.SyncEffects),
        _ => Catalog
    };

    private static IReadOnlyList<EffectItem> AuxiliaryCatalog((string Effect, string Name)[] effects) =>
        effects.Select(effect =>
        {
            string id = effect.Effect switch
            {
                "Single" => "static-solid", "Breathing" => "breathing", "Wave" => "wave",
                "Impact" => "ripple", "Raindrop" => "rain", _ => "flow"
            };
            EffectItem item = Catalog.First(item => item.Id == id);
            return item with { Name = effect.Name, Desc = effect.Name };
        }).ToArray();

    private readonly DeviceState[] _states = [new("flow"), new("static-gradient"), new("static-solid"), new("static-solid"), new("static-solid")];
    private readonly DispatcherTimer _animationTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private LightingDeviceKind _device = LightingDeviceKind.Keyboard;
    private string _layoutId = "tongfang-ansi-101";
    private bool _baolongdaPreview;
    private string? _whitePreview;
    private int PreviewBrightnessLevels => _baolongdaPreview ? WpfBackend.BaolongdaKeyboardBrightnessMax : 4;
    private string _category = "all";
    private Color[] _frame = [];
    private LinearRgba[] _composite = [];
    private LedPoint[] _effectPoints = [];
    private double _lastFrameTime;
    private int _heldIndex = -1;
    private bool _loading = true;
    private bool _editingMask;
    private Color _brushColor = Color.FromRgb(255, 106, 26);

    private DeviceState CurrentState => _states[(int)_device];
    private PreviewLayer CurrentLayer => CurrentState.Selected;
    private static string L(string chinese, string english) => WpfStrings.L(chinese, english);
    private static Color HexColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private EffectItem? FindEffect(string id) => CurrentCatalog.Concat(Catalog).Concat(SingleZoneCatalog).FirstOrDefault(item => item.Id == id);

    public LightingConsoleView()
    {
        InitializeComponent();
        PageTitle.Text = L("灯光控制", "Lighting");
        PageSubtitle.Text = L("选择灯效、颜色与参数，实时查看灯光预览", "Choose effects, colors and parameters to preview lighting");
        PreviewBadge.Text = L("模拟设备 · 不下发硬件", "Simulated · no hardware writes");
        KeyboardTab.Content = L("键盘灯", "Keyboard");
        LightbarTab.Content = L("灯带", "Lightbar");
        LogoTab.Content = L("Logo 灯", "Logo");
        HingeTab.Content = WpfStrings.LightingHinge;
        SyncTab.Content = WpfStrings.LightingSync;
        LayoutLabel.Text = L("布局", "Layout");
        PreviewModeLabel.Text = L("分区", "Zones");
        PreviewModeSelector.Items.Add(new ListBoxItem { Content = L("单键 RGB", "Per-key RGB"), Tag = false });
        PreviewModeSelector.Items.Add(new ListBoxItem { Content = L("单分区", "Single zone"), Tag = true });
        PreviewModeSelector.Items.Add(new ListBoxItem { Content = L("宝龙达", "Baolongda"), Tag = "baolongda" });
        PreviewModeSelector.Items.Add(new ListBoxItem { Content = L("白光", "White"), Tag = "white" });
        PreviewModeSelector.Items.Add(new ListBoxItem { Content = L("IP3 白光", "IP3 white"), Tag = "white-ip3" });
        PreviewModeSelector.Items.Add(new ListBoxItem { Content = L("星耀白光", "Xingyao white"), Tag = "white-xingyao" });
        PreviewModeSelector.SelectedIndex = 0;
        BrightnessLabel.Text = L("总亮度", "Brightness");
        GalleryTitle.Text = L("灯效", "Effects");
        LayersTitle.Text = L("灯效图层", "Layers");
        AddLayerButton.Content = L("＋ 叠加", "+ Layer");
        ResetButton.Content = L("恢复本层默认", "Reset layer");
        ApplyButton.Content = L("应用预览", "Apply preview");
        PowerSwitch.Content = L("灯光", "Light");
        BlendTitle.Text = L("混合与作用范围", "Blending and selection");
        BlendLabel.Text = L("混合模式", "Blend mode");
        OpacityLabel.Text = L("不透明度", "Opacity");
        LumaKeySwitch.Content = L("亮度键控", "Luma key");
        LumaKeySwitch.ToolTip = L("按图层亮度控制透明度，暗部更透明", "Use layer brightness as opacity so dark areas remain transparent");
        MaskEditButton.Content = L("编辑选区", "Edit selection");
        MaskAllButton.Content = L("全选", "All");
        MaskInvertButton.Content = L("反选", "Invert");
        MaskClearButton.Content = L("清空", "Clear");
        foreach (BlendMode mode in Enum.GetValues<BlendMode>())
            BlendSelector.Items.Add(new ListBoxItem { Tag = mode, Content = BlendName(mode) });
        _statusTimer.Tick += (_, _) => { _statusTimer.Stop(); StatusText.Text = ""; StatusText.Visibility = Visibility.Collapsed; };
        _animationTimer.Tick += (_, _) => { if (_runtimeBackend != null) UpdateRuntimeFrame(); else UpdatePreview(); };
        Preview.SegmentPressed += OnPreviewSegmentPressed;
        Preview.MouseLeftButtonUp += (_, _) => ReleasePreviewKey();
        Preview.MouseLeave += (_, _) => ReleasePreviewKey();
        Loaded += (_, _) => { if (_runtimeBackend != null) RefreshRuntimeVisibility(); else if (_nativeChannels == null) { RefreshSimulatedChannels(); SelectDevice(_device); } else RefreshNativeChannel(); };
        Unloaded += (_, _) =>
        {
            if (_lightingConfigPopup != null) _lightingConfigPopup.IsOpen = false;
            _animationTimer.Stop();
            _statusTimer.Stop();
            ReleasePreviewKey();
            if (_runtimeBackend != null)
            {
                TopLapLightingService.SetPreviewVisible(this, false);
                TopLapLightingService.DeviceStateApplied -= OnRuntimeStateApplied;
            }
        };
        IsVisibleChanged += (_, _) => { UpdateAnimationState(); if (_runtimeBackend != null) RefreshRuntimeVisibility(); };
        foreach (KeyboardLayoutDefinition layout in KeyboardLayoutLibrary.All)
            KeyboardLayoutSelector.Items.Add(new ListBoxItem { Content = layout.Name, Tag = layout.Id });
        KeyboardLayoutSelector.SelectedIndex = 0;
        KeyboardTab.IsChecked = true;
        _loading = false;
        SelectDevice(_device);
    }

    private static string BlendName(BlendMode mode) => mode switch
    {
        BlendMode.Normal => L("正常", "Normal"),
        BlendMode.Add => L("叠加", "Add"),
        BlendMode.Screen => L("滤色", "Screen"),
        _ => L("正片叠底", "Multiply")
    };

    internal void RefreshSimulatedChannels()
    {
        if (_nativeChannels != null) return;
        foreach (var (tab, key) in new[]
        {
            (LightbarTab, "light_strip_ui"), (LogoTab, "light_logo_ui"),
            (HingeTab, "light_hinge_ui"), (SyncTab, "light_sync_ui")
        })
        {
            tab.Visibility = string.Equals(MROToolkit.AppConfig.GetString(key), "hide", StringComparison.OrdinalIgnoreCase)
                ? Visibility.Collapsed : Visibility.Visible;
            if (tab.Visibility == Visibility.Collapsed && tab.IsChecked == true) KeyboardTab.IsChecked = true;
        }
    }

    private void DeviceTab_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        LightingDeviceKind kind = ReferenceEquals(sender, LightbarTab) ? LightingDeviceKind.Lightbar
            : ReferenceEquals(sender, LogoTab) ? LightingDeviceKind.Logo
            : ReferenceEquals(sender, HingeTab) ? LightingDeviceKind.Hinge
            : ReferenceEquals(sender, SyncTab) ? LightingDeviceKind.Sync : LightingDeviceKind.Keyboard;
        if (kind == _device) return;
        _category = "all";
        SelectDevice(kind);
    }

    private void KeyboardLayout_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || KeyboardLayoutSelector.SelectedItem is not ListBoxItem { Tag: string id } || id == _layoutId) return;
        ReleasePreviewKey();
        _layoutId = id;
        Preview.KeyboardLayoutId = id;
        foreach (PreviewLayer layer in _states[0].Layers)
        {
            layer.Mask = null;
            layer.Painted.Clear();
            layer.Frame = [];
            layer.Effect.Reset();
            layer.Dirty = true;
        }
        SelectDevice(_device);
        SetStatus(L("键盘布局已切换", "Keyboard layout changed"));
    }

    private void PreviewMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PreviewModeSelector.SelectedItem is not ListBoxItem item) return;
        _baolongdaPreview = item.Tag as string == "baolongda";
        _whitePreview = item.Tag is string profile && profile.StartsWith("white", StringComparison.Ordinal) ? profile : null;
        bool singleZone = _baolongdaPreview || _whitePreview != null || item.Tag is true;
        RefreshSimulatedChannels();
        ReleasePreviewKey();
        Preview.SingleZone = singleZone;
        _category = "all";
        if (singleZone)
        {
            _states[0].Layers.RemoveAll(layer => !SingleZoneAllowed.Contains(layer.Effect.Id));
            if (_states[0].Layers.Count == 0) _states[0].Layers.Add(new PreviewLayer("static-solid"));
            if (!_states[0].Layers.Contains(_states[0].Selected)) _states[0].Selected = _states[0].Layers[0];
        }
        else
        {
            _states[0].Layers.RemoveAll(layer => layer.Effect.Id.StartsWith("single-", StringComparison.Ordinal));
            if (_states[0].Layers.Count == 0) _states[0].Layers.Add(new PreviewLayer("static-solid"));
            if (!_states[0].Layers.Contains(_states[0].Selected)) _states[0].Selected = _states[0].Layers[0];
        }
        foreach (PreviewLayer layer in _states[0].Layers)
        {
            layer.Mask = null;
            layer.Painted.Clear();
            layer.Effect.Reset();
            layer.Dirty = true;
        }
        SelectDevice(_device);
        if (_baolongdaPreview && !CurrentCatalog.Any(effect => effect.Id == CurrentLayer.Effect.Id))
            ReplaceSelectedEffect("static-solid");
        RefreshSimulatedChannels();
    }

    private void SelectDevice(LightingDeviceKind kind)
    {
        ReleasePreviewKey();
        _device = kind;
        _editingMask = false;
        bool keyboard = kind == LightingDeviceKind.Keyboard;
        Preview.Device = kind;
        KeyboardPreviewCard.Visibility = keyboard && _whitePreview == null ? Visibility.Visible : Visibility.Collapsed;
        LayersCard.Visibility = keyboard && !Preview.SingleZone ? Visibility.Visible : Visibility.Collapsed;
        BlendSection.Visibility = keyboard && !Preview.SingleZone ? Visibility.Visible : Visibility.Collapsed;
        UpdateEditorLayout();
        _effectPoints = keyboard ? Preview.EffectPoints() : [];
        _frame = new Color[_effectPoints.Length];
        _composite = new LinearRgba[_effectPoints.Length];
        _lastFrameTime = _clock.Elapsed.TotalSeconds;
        BuildCategories();
        RefreshEditor();
    }

    private void PageScroll_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateConsoleLayout();
    }

    private void UpdateConsoleLayout()
    {
        bool singleZone = Preview.SingleZone && (_nativeChannels != null || _device == LightingDeviceKind.Keyboard);
        if (_nativeChannels == null && _runtimeBackend == null)
        {
            var target = (StackPanel)(singleZone ? ControlCard.Child : KeyboardPreviewCard.Child);
            if (!ReferenceEquals(LayoutPickerPanel.Parent, target))
            {
                ((Panel)LayoutPickerPanel.Parent).Children.Remove(LayoutPickerPanel);
                target.Children.Insert(singleZone ? 0 : 1, LayoutPickerPanel);
            }
        }
        ResetButton.Content = singleZone ? L("恢复默认", "Reset defaults") : L("恢复本层默认", "Reset layer");
        BaolongdaLogoPreview.Visibility = _nativeChannels == null && _baolongdaPreview
            && _device == LightingDeviceKind.Keyboard ? Visibility.Visible : Visibility.Collapsed;
        bool hasPreview = KeyboardPreviewCard.Visibility == Visibility.Visible;
        bool stacked = !hasPreview;
        bool white = _nativeChannels == null && _whitePreview != null && _device == LightingDeviceKind.Keyboard;
        if (_nativeChannels == null)
        {
            EffectColumn.Visibility = white ? Visibility.Collapsed : Visibility.Visible;
            EditorColumns.Visibility = white ? Visibility.Collapsed : Visibility.Visible;
            PreviewActions.Visibility = white ? Visibility.Collapsed : Visibility.Visible;
            WhitePreviewHost.Visibility = white ? Visibility.Visible : Visibility.Collapsed;
            LayoutLabel.Visibility = white ? Visibility.Collapsed : Visibility.Visible;
            KeyboardLayoutSelector.Visibility = white ? Visibility.Collapsed : Visibility.Visible;
            if (white) StatusText.Visibility = Visibility.Collapsed;
            if (white) BuildWhitePreview();
        }
        Grid.SetColumnSpan(KeyboardPreviewCard, 1);
        Grid.SetColumn(EffectColumn, stacked ? 0 : 2);
        Grid.SetColumnSpan(EffectColumn, stacked ? 3 : 1);
        Grid.SetColumnSpan(ControlCard, stacked ? 3 : 1);
        Grid.SetRow(EffectColumn, 0);
        Grid.SetRow(ControlCard, white ? 0 : 1);
        Grid.SetRowSpan(EffectColumn, hasPreview ? 2 : 1);
        EffectColumn.Margin = stacked ? new Thickness(0, 0, 0, 10) : new Thickness(0);
        GalleryCard.Height = hasPreview ? Math.Clamp(PageScroll.ActualHeight * 0.9, 360, 720) : double.NaN;
        GalleryCard.MaxHeight = stacked ? 300 : double.PositiveInfinity;
    }

    private void EditorColumns_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateEditorLayout();

    private void UpdateEditorLayout()
    {
        UpdateConsoleLayout();
        bool keyboard = _device == LightingDeviceKind.Keyboard;
        bool sideBySide = keyboard && !Preview.SingleZone && EditorColumns.ActualWidth >= 640;
        ParametersColumn.Width = new GridLength(sideBySide ? 1.4 : 1, GridUnitType.Star);
        EditorGapColumn.Width = new GridLength(sideBySide ? 8 : 0);
        BlendColumn.Width = sideBySide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(BlendSection, sideBySide ? 2 : 0);
        Grid.SetRow(BlendSection, sideBySide ? 0 : 1);
        BlendSection.BorderThickness = sideBySide ? new Thickness(1, 0, 0, 0) : new Thickness(0, 1, 0, 0);
        BlendSection.Padding = sideBySide ? new Thickness(10, 0, 0, 0) : new Thickness(0, 8, 0, 0);
        BlendSection.Margin = sideBySide ? new Thickness(0) : new Thickness(0, 8, 0, 0);
    }

    private void EffectScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        bool atStart = e.Delta > 0 && EffectScroll.VerticalOffset <= 0;
        bool atEnd = e.Delta < 0 && EffectScroll.VerticalOffset >= EffectScroll.ScrollableHeight;
        if (!atStart && !atEnd && EffectScroll.ScrollableHeight > 0) return;
        // 灯效列表到达边缘后，将滚轮交给页面整体滚动。
        e.Handled = true;
        PageScroll.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = System.Windows.Input.Mouse.MouseWheelEvent,
            Source = PageScroll
        });
    }

    private void EffectList_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        EffectList.Columns = Math.Max(1, (int)Math.Floor(e.NewSize.Width / 238));
    }

    private void BuildCategories()
    {
        CategoryPanel.Children.Clear();
        bool singleZone = Preview.SingleZone && _device == LightingDeviceKind.Keyboard;
        bool showCategories = !singleZone && _device == LightingDeviceKind.Keyboard;
        CategoryPanel.Visibility = showCategories ? Visibility.Visible : Visibility.Collapsed;
        if (!showCategories) return;
        List<(string Id, string Name)> categories =
        [
            ("all", L("全部", "All")), ("static", L("静态", "Static")),
            ("dynamic", L("动态", "Dynamic")), ("interactive", L("交互", "Interactive")),
            ("linked", L("联动", "Linked")), ("custom", L("自定义", "Custom"))
        ];
        if (HasFirmwarePresets) categories.Add(("firmware", L("内置", "Built-in")));
        foreach ((string id, string name) in categories)
        {
            if (Preview.SingleZone && _device == LightingDeviceKind.Keyboard
                && id != "all" && !CurrentCatalog.Any(item => item.Group == id)) continue;
            var chip = new ToggleButton { Style = (Style)FindResource("CategoryChip"), Content = name, IsChecked = _category == id };
            chip.Click += (_, _) => { _category = id; BuildCategories(); BuildEffectList(); };
            CategoryPanel.Children.Add(chip);
        }
    }

    private void BuildEffectList()
    {
        EffectList.Children.Clear();
        if (_category == "firmware" && HasFirmwarePresets) { BuildFirmwareEffectList(); return; }
        List<EffectItem> visible = CurrentCatalog.Where(item => _runtimeCatalog != null || (_device == LightingDeviceKind.Keyboard
                ? !Preview.SingleZone || SingleZoneAllowed.Contains(item.Id)
                : _device is LightingDeviceKind.Hinge or LightingDeviceKind.Sync || NonPerKeyAllowed.Contains(item.Id)))
            .Where(item => _category == "all" || item.Group == _category).ToList();
        GalleryCount.Text = visible.Count.ToString(CultureInfo.InvariantCulture);
        foreach (EffectItem item in visible)
        {
            var row = new DockPanel { Margin = new Thickness(3), MinHeight = 58 };
            if (_device == LightingDeviceKind.Keyboard && !Preview.SingleZone && !RuntimeFirmware)
            {
                var add = MakeButton("＋", L("添加叠加灯效", "Add overlay"), () => AddOverlay(item.Id));
                add.Padding = new Thickness(0);
                add.Width = 26;
                add.Height = 26;
                add.VerticalAlignment = VerticalAlignment.Center;
                add.Margin = new Thickness(3, 0, 0, 0);
                DockPanel.SetDock(add, Dock.Right);
                row.Children.Add(add);
            }
            var radio = new RadioButton
            {
                GroupName = "LightingEffects_" + (int)_device,
                Style = (Style)FindResource("EffectCard"),
                IsChecked = !RuntimeFirmware && CurrentLayer.Effect.Id == item.Id,
                ToolTip = item.Desc,
                Content = BuildEffectContent(item)
            };
            radio.Checked += (_, _) =>
            {
                if (RuntimeFirmware || CurrentLayer.Effect.Id != item.Id) SelectRuntimeSoftwareEffect(item.Id);
            };
            row.Children.Add(radio);
            EffectList.Children.Add(row);
        }
    }

    private Grid BuildEffectContent(EffectItem item)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Background = BuildGradient(item.Palette),
            Child = LightingEffectIconFactory.Create(item.Icon, ContrastBrush(item.Palette), 19)
        });
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(new TextBlock { Text = item.Name, FontWeight = FontWeights.SemiBold });
        var description = new TextBlock { Text = item.Desc, FontSize = 11, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        description.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        if (!string.IsNullOrEmpty(item.Desc)) copy.Children.Add(description);
        Grid.SetColumn(copy, 2);
        grid.Children.Add(copy);
        return grid;
    }

    private void ReplaceSelectedEffect(string effectId)
    {
        ReleasePreviewKey();
        PreviewLayer previous = CurrentLayer;
        var replacement = new PreviewLayer(effectId)
        {
            Blend = previous.Blend, Opacity = previous.Opacity, Enabled = previous.Enabled, LumaKey = previous.LumaKey
        };
        int index = CurrentState.Layers.IndexOf(previous);
        CurrentState.Layers[index] = replacement;
        CurrentState.Selected = replacement;
        RefreshEditor();
        SetStatus(L("灯效已切换", "Effect changed"));
    }

    private void RefreshEditor()
    {
        UpdateControls();
        BuildEffectList();
        BuildLayerList();
        UpdatePreview();
    }

    private void UpdateControls()
    {
        _loading = true;
        PreviewLayer layer = CurrentLayer;
        EffectItem? item = FindEffect(layer.Effect.Id);
        EffectName.Text = item?.Name ?? layer.Effect.Name;
        EffectDesc.Text = _device == LightingDeviceKind.Keyboard
            ? L(CurrentState.Layers.IndexOf(layer) == CurrentState.Layers.Count - 1 ? "主灯效" : "叠加灯效",
                CurrentState.Layers.IndexOf(layer) == CurrentState.Layers.Count - 1 ? "Main effect" : "Overlay")
            : item?.Desc ?? "";
        PowerSwitch.IsChecked = CurrentState.PowerOn;
        bool steppedBrightness = Preview.SingleZone && _device == LightingDeviceKind.Keyboard || RuntimeBrightnessSteps > 0;
        BrightnessSlider.Minimum = steppedBrightness ? 1 : 0;
        BrightnessSlider.Maximum = steppedBrightness ? BrightnessLevels : 100;
        BrightnessSlider.Value = steppedBrightness ? Math.Clamp((int)Math.Round(CurrentState.Brightness * BrightnessLevels / 100.0), 1, BrightnessLevels) : CurrentState.Brightness;
        BrightnessValue.Text = steppedBrightness ? $"{BrightnessSlider.Value:0}/{BrightnessLevels}" : $"{CurrentState.Brightness}%";
        BrightnessSlider.IsEnabled = CurrentState.PowerOn;
        ((FrameworkElement)BrightnessSlider.Parent).Visibility = RuntimeNative
            && _runtimeCapabilities?["EffectParams"]?[NativeEffect(layer.Effect.Id)]?["Brightness"]?.GetValue<bool>() == false
                ? Visibility.Collapsed : Visibility.Visible;
        ParameterPanel.IsEnabled = CurrentState.PowerOn;
        OpacitySlider.Value = layer.Opacity;
        LumaKeySwitch.IsChecked = layer.LumaKey;
        foreach (ListBoxItem entry in BlendSelector.Items)
            if (entry.Tag is BlendMode mode && mode == layer.Blend) BlendSelector.SelectedItem = entry;
        MaskEditButton.IsChecked = _editingMask;
        Preview.SelectionMask = layer.Mask;
        Preview.EditingSelection = _editingMask;
        PreviewTitle.Text = L("键盘预览", "Keyboard preview");
        PreviewSubtitle.Text = Preview.SingleZone ? L("· 单分区", "· Single zone")
            : "· " + L($"{CurrentState.Layers.Count} 层", $"{CurrentState.Layers.Count} layers");
        PreviewState.Text = CurrentState.PowerOn
            ? L($"实时预览 · {CurrentState.Layers.Count} 层", $"Live preview · {CurrentState.Layers.Count} layers")
            : L("灯光已关闭", "Light off");
        UpdateConnectionHeader();
        DeviceStatus.Text = _device switch
        {
            LightingDeviceKind.Lightbar => L("灯带 · 模拟设备", "Lightbar · simulated"),
            LightingDeviceKind.Logo => L("Logo 灯 · 模拟设备", "Logo · simulated"),
            LightingDeviceKind.Hinge => L("铰链灯 · 模拟设备", "Hinge · simulated"),
            LightingDeviceKind.Sync => L("同步灯 · 模拟设备", "Sync · simulated"),
            _ => L($"键盘灯 · {Preview.SegmentCount} 键 · 模拟设备", $"Keyboard · {Preview.SegmentCount} keys · simulated")
        };
        BuildParameters();
        BuildZones();
        UpdateSelectionCount();
        if (_runtimeDevice != null) DeviceStatus.Text = _runtimeDevice.Name;
        _loading = false;
        RefreshFirmwareControls();
    }

    private void Brightness_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        bool stepped = Preview.SingleZone && _device == LightingDeviceKind.Keyboard || RuntimeBrightnessSteps > 0;
        CurrentState.Brightness = (int)Math.Round(stepped ? BrightnessSlider.Value * 100.0 / BrightnessLevels : BrightnessSlider.Value);
        BrightnessValue.Text = stepped ? $"{BrightnessSlider.Value:0}/{BrightnessLevels}" : $"{CurrentState.Brightness}%";
        UpdatePreview();
    }

    private void PowerSwitch_Click(object sender, RoutedEventArgs e)
    {
        CurrentState.PowerOn = PowerSwitch.IsChecked == true;
        UpdateControls();
        UpdatePreview();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        ReplaceSelectedEffect(CurrentLayer.Effect.Id);
        SetStatus(L("本层参数已恢复默认", "Layer parameters reset"));
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_runtimeBackend != null)
        {
            if (SubmitRuntimeState()) SetStatus(L("灯光设置已应用", "Lighting settings applied"));
            return;
        }
        UpdatePreview();
        SetStatus(L("预览已更新", "Preview updated"));
    }

    internal void SetStatus(string text)
    {
        StatusText.Text = text;
        StatusText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void UpdateAnimationState()
    {
        if (_runtimeBackend != null)
        {
            if (IsLoaded && IsVisible) _animationTimer.Start(); else _animationTimer.Stop();
            return;
        }
        bool shouldRun = IsLoaded && IsVisible && (_nativeChannels != null
            ? _nativeChannel?.Keyboard != null || _nativeChannel?.SingleZoneColor != null
            : CurrentState.PowerOn && _device == LightingDeviceKind.Keyboard);
        if (shouldRun) _animationTimer.Start();
        else _animationTimer.Stop();
    }

    private void UpdatePreview()
    {
        if (_runtimeBackend != null) { SubmitRuntimeState(); UpdateRuntimeFrame(); return; }
        if (_nativeChannels != null) { UpdateNativeFrame(); return; }
        if (_device != LightingDeviceKind.Keyboard) { UpdateAnimationState(); return; }
        double time = _clock.Elapsed.TotalSeconds;
        float dt = (float)Math.Clamp(time - _lastFrameTime, 0, 0.1);
        _lastFrameTime = time;
        Array.Clear(_composite);
        if (CurrentState.PowerOn)
        {
            // 列表顶部为上层，从底层开始在线性光中逐层合成。
            for (int index = CurrentState.Layers.Count - 1; index >= 0; index--)
            {
                PreviewLayer layer = CurrentState.Layers[index];
                EnsureLayerReady(layer);
                if (!layer.Enabled || layer.Opacity <= 0) continue;
                Array.Clear(layer.Frame);
                layer.Effect.Render(layer.Frame, new EffectContext(time, dt, _effectPoints, aspect: Preview.EffectAspect));
                for (int i = 0; i < _frame.Length; i++)
                {
                    if (layer.Mask is not null && !layer.Mask.Contains(i)) continue;
                    Rgba.Blend(ref _composite[i], layer.Frame[i], layer.Blend, (float)(layer.Opacity / 100), layer.LumaKey);
                }
            }
        }
        for (int i = 0; i < _frame.Length; i++)
        {
            RgbColor color = _composite[i].Scale(CurrentState.Brightness / 100f).ToOpaqueSrgb();
            _frame[i] = Color.FromRgb(color.R, color.G, color.B);
        }
        Preview.SetFrame(_frame);
        UpdateAnimationState();
    }

    private void EnsureLayerReady(PreviewLayer layer)
    {
        if (layer.Frame.Length != _effectPoints.Length)
        {
            layer.Frame = new RgbColor[_effectPoints.Length];
            layer.Effect.AttachLayout(_effectPoints, StringComparer.Ordinal.GetHashCode(_layoutId));
            layer.Dirty = true;
        }
        if (!layer.Dirty) return;
        layer.Effect.Configure(new ParamReader(layer.Effect.Schema, layer.Parameters));
        layer.Effect.SetKeyColors(layer.Painted);
        layer.Dirty = false;
    }

    private void OnPreviewSegmentPressed(int index, int row, int column)
    {
        if (_editingMask)
        {
            HashSet<int> mask = CurrentLayer.Mask ??= Enumerable.Range(0, _effectPoints.Length).ToHashSet();
            if (!mask.Add(index)) mask.Remove(index);
            Preview.SelectionMask = mask;
            UpdateSelectionCount();
            UpdatePreview();
            return;
        }
        if (!CurrentState.PowerOn) return;
        if (CurrentLayer.Effect.Id == "custom-paint")
        {
            CurrentLayer.Painted[index] = $"#{_brushColor.R:X2}{_brushColor.G:X2}{_brushColor.B:X2}";
            CurrentLayer.Dirty = true;
        }
        ReleasePreviewKey();
        if ((uint)index >= (uint)_effectPoints.Length) return;
        LedPoint point = _effectPoints[index];
        foreach (PreviewLayer layer in CurrentState.Layers)
        {
            EnsureLayerReady(layer);
            if (layer.Enabled && (layer.Mask is null || layer.Mask.Contains(index)))
                layer.Effect.Trigger(index, point.Zone, point.X, point.Y, _clock.Elapsed.TotalSeconds);
        }
        _heldIndex = index;
        if (_runtimeBackend != null && _runtimeDevice != null) _runtimeBackend.Trigger(_runtimeDevice.Key, index, true);
        UpdatePreview();
    }

    private void ReleasePreviewKey()
    {
        if (_runtimeBackend != null && _runtimeDevice != null && _heldIndex >= 0)
            _runtimeBackend.Trigger(_runtimeDevice.Key, _heldIndex, false);
        if (_heldIndex >= 0)
            foreach (PreviewLayer layer in CurrentState.Layers) layer.Effect.Release(_heldIndex, _clock.Elapsed.TotalSeconds);
        _heldIndex = -1;
    }

    private Button MakeButton(string content, string tooltip, Action action)
    {
        var button = new Button { Content = content, ToolTip = tooltip };
        button.SetResourceReference(StyleProperty, "FlatButton");
        button.Click += (_, _) => action();
        return button;
    }

    private static LinearGradientBrush BuildGradient(string[] hexes)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        Color[] colors = hexes.Select(HexColor).ToArray();
        for (int i = 0; i < colors.Length; i++)
        {
            brush.GradientStops.Add(new GradientStop(colors[i], colors.Length == 1 ? 0 : i / (double)(colors.Length - 1)));
        }
        return brush;
    }

    private static Brush ContrastBrush(string[] hexes)
    {
        Color[] colors = hexes.Select(HexColor).ToArray();
        double luminance = colors.Average(color => (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255);
        return new SolidColorBrush(luminance > 0.58
            ? Color.FromRgb(28, 36, 48)
            : Color.FromRgb(244, 248, 252));
    }
}
