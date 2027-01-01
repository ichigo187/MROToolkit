using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using MROToolkit.Desktop.Services;

namespace MROToolkit.Desktop;

public partial class LightingConsoleView
{
    private JsonObject? _runtimeFirmware;
    private JsonObject? _runtimeFirmwareCapabilities;
    private bool _applyingFirmware;
    private bool _runtimeFirmwareActive;
    private bool RuntimeFirmware => _runtimeDevice != null && _runtimeFirmwareActive;
    private bool HasFirmwarePresets => _runtimeFirmware?["Supported"]?.GetValue<bool>() == true
        && _runtimeFirmwareCapabilities?["CanSwitchMode"]?.GetValue<bool>() == true
        && _runtimeFirmware?["Presets"] is JsonArray { Count: > 0 };

    // 固件预设沿用对应软件灯效的图标和渐变色。
    private static readonly Dictionary<string, (string Icon, string Palette)> FirmwareAppearance = new(StringComparer.Ordinal)
    {
        ["rk-1"] = ("static-solid", "static-solid"),
        ["rk-2"] = ("breathing", "breathing"),
        ["rk-3"] = ("rainbow", "rainbow"),
        ["rk-4"] = ("reactive-key", "reactive-key"),
        ["rk-5"] = ("rain", "rain"),
        ["rk-6"] = ("color-cycle", "rainbow"),
        ["rk-7"] = ("ripple", "ripple"),
        ["rk-8"] = ("sparkle", "sparkle"),
        ["rk-9"] = ("scan", "scan"),
        ["rk-10"] = ("flow", "flow"),
        ["rk-11"] = ("wave", "wave"),
        ["rk-12"] = ("beam", "beam"),
        ["rk-13"] = ("audio-viz", "audio-viz"),
        ["rk-14"] = ("vortex", "vortex"),
        ["rk-15"] = ("meteor", "rainbow"),
        ["rk-16"] = ("aurora", "fire"),
        ["rk-18"] = ("power", "off")
    };

    private void BuildFirmwareEffectList()
    {
        var presets = (_runtimeFirmware?["Presets"] as JsonArray ?? [])
            .OfType<JsonObject>().Where(item => item["IsCustom"]?.GetValue<bool>() != true).ToArray();
        GalleryCount.Text = presets.Length.ToString();
        foreach (var preset in presets)
        {
            string id = preset["Id"]!.GetValue<string>();
            var appearance = FirmwareAppearance.GetValueOrDefault(id, (Icon: "static-solid", Palette: "static-solid"));
            string[] palette = appearance.Palette == "off" ? ["#9aa4ad", "#5c6670"]
                : Catalog.First(item => item.Id == appearance.Palette).Palette;
            var item = new EffectItem(id, FirmwarePresetName(preset), L("键盘内置灯效", "Keyboard built-in effect"),
                "firmware", appearance.Icon, palette);
            var radio = new RadioButton
            {
                GroupName = "FirmwareEffects_" + GetHashCode(),
                Style = (Style)FindResource("EffectCard"), Content = BuildEffectContent(item),
                IsChecked = RuntimeFirmware && _runtimeFirmware?["ActivePreset"]?.GetValue<string>() == id,
                Margin = new Thickness(3), MinHeight = 58
            };
            radio.Checked += async (_, _) => await ApplyFirmwareAsync(id, new JsonObject());
            EffectList.Children.Add(radio);
        }
    }

    private static string FirmwarePresetName(JsonObject preset) =>
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en"
            ? preset["NameEn"]?.GetValue<string>() ?? preset["Name"]!.GetValue<string>()
            : preset["Name"]!.GetValue<string>();

    private void RefreshFirmwareControls()
    {
        bool firmware = RuntimeFirmware;
        LayersCard.IsEnabled = BlendSection.IsEnabled = !firmware;
        LayersCard.ToolTip = BlendSection.ToolTip = firmware
            ? L("内置灯效启用时无法编辑灯效图层", "Layers are unavailable while a built-in effect is active") : null;
        Preview.IsHitTestVisible = !firmware;
        ResetButton.IsEnabled = ApplyButton.IsEnabled = PowerSwitch.IsEnabled = !firmware;
        ((FrameworkElement)BrightnessSlider.Parent).Visibility = firmware ? Visibility.Collapsed : Visibility.Visible;
        if (!firmware) return;
        var preset = (_runtimeFirmware?["Presets"] as JsonArray)?.OfType<JsonObject>()
            .FirstOrDefault(item => item["Id"]?.GetValue<string>() == _runtimeFirmware?["ActivePreset"]?.GetValue<string>());
        EffectName.Text = preset == null ? L("内置灯效", "Built-in effect") : FirmwarePresetName(preset);
        EffectDesc.Text = L("由键盘运行，选择软件灯效可恢复图层编辑", "Runs on the keyboard. Select a software effect to edit layers.");
        ParameterPanel.Children.Clear();
        ParameterPanel.IsEnabled = true;
        if (preset == null) return;
        AddFirmwareSlider(L("亮度", "Brightness"), "Brightness", 0, 100, 100);
        if (preset["HasSpeed"]?.GetValue<bool>() == true)
            AddFirmwareSlider(L("速度", "Speed"), "Speed", 1, 10, 5);
        if (preset["EditableColor"]?.GetValue<bool>() == true)
            BuildFirmwareColors(preset);
        if (preset["DirectionKind"]?.GetValue<string>() is { } direction && direction != "None")
            AddFirmwareSlider(L("方向", "Direction"), "Direction", direction == "Wave4" ? 1 : 0, direction == "Wave4" ? 4 : 1,
                direction == "Wave4" ? 1 : 0);
    }

    private void BuildFirmwareColors(JsonObject preset)
    {
        bool palette = preset["ColorBehavior"]?.GetValue<string>() == "Palette7";
        var colors = (_runtimeFirmware?["CurrentParams"]?["Colors"] as JsonArray)?.OfType<JsonObject>()
            .Select(color => System.Windows.Media.Color.FromRgb((byte)color["R"]!.GetValue<int>(),
                (byte)color["G"]!.GetValue<int>(), (byte)color["B"]!.GetValue<int>())).Take(palette ? 7 : 1).ToList() ?? [];
        if (colors.Count == 0)
            colors.AddRange((palette ? new[] { "#ff0000", "#ff8000", "#ffff00", "#00ff00", "#00ffff", "#0000ff", "#ff00ff" }
                : new[] { "#ff0000" }).Select(HexColor));
        JsonArray SerializeColors() => new(colors.Select(color => (JsonNode)new JsonObject
            { ["R"] = (int)color.R, ["G"] = (int)color.G, ["B"] = (int)color.B, ["A"] = 255 }).ToArray());
        ParameterPanel.Children.Add(new TextBlock { Text = L("颜色", "Colors"), Margin = new Thickness(0, 4, 0, 4) });
        var row = new WrapPanel();
        for (int i = 0; i < colors.Count; i++)
        {
            int index = i;
            var color = colors[index];
            var button = InlineColorPicker.CreatePresetButton(System.Drawing.Color.FromArgb(color.R, color.G, color.B));
            button.Click += (_, _) => ColorPickerPanel.Open(button, colors[index], selected =>
            {
                colors[index] = selected;
                _ = ApplyFirmwareParameterAsync("Colors", SerializeColors());
            });
            row.Children.Add(button);
        }
        if (palette)
        {
            var add = MakeButton("＋", L("增加颜色", "Add color"), () =>
            { colors.Add(System.Windows.Media.Colors.White); _ = ApplyFirmwareParameterAsync("Colors", SerializeColors()); });
            add.IsEnabled = colors.Count < 7;
            var remove = MakeButton("−", L("删除末尾颜色", "Remove last color"), () =>
            { colors.RemoveAt(colors.Count - 1); _ = ApplyFirmwareParameterAsync("Colors", SerializeColors()); });
            remove.IsEnabled = colors.Count > 1;
            row.Children.Add(add);
            row.Children.Add(remove);
        }
        ParameterPanel.Children.Add(row);
    }

    private void AddFirmwareSlider(string label, string key, int minimum, int maximum, int fallback)
    {
        var panel = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
        panel.Children.Add(new TextBlock { Text = label, Width = 76, VerticalAlignment = VerticalAlignment.Center });
        var value = new TextBlock { Width = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(value, Dock.Right);
        panel.Children.Add(value);
        var slider = new Slider { Minimum = minimum, Maximum = maximum, TickFrequency = 1, IsSnapToTickEnabled = true,
            Value = _runtimeFirmware?["CurrentParams"]?[key]?.GetValue<int>() ?? fallback };
        slider.SetResourceReference(StyleProperty, "RoundSlider");
        value.Text = slider.Value.ToString("0");
        slider.ValueChanged += (_, _) => value.Text = slider.Value.ToString("0");
        // 松开鼠标或完成键盘操作后提交，避免拖动期间连续写入设备。
        slider.PreviewMouseLeftButtonUp += async (_, _) => await ApplyFirmwareParameterAsync(key, JsonValue.Create((int)slider.Value));
        slider.PreviewKeyUp += async (_, e) =>
        {
            if (e.Key is System.Windows.Input.Key.Left or System.Windows.Input.Key.Right or System.Windows.Input.Key.Up
                or System.Windows.Input.Key.Down or System.Windows.Input.Key.Home or System.Windows.Input.Key.End
                or System.Windows.Input.Key.PageUp or System.Windows.Input.Key.PageDown)
                await ApplyFirmwareParameterAsync(key, JsonValue.Create((int)slider.Value));
        };
        panel.Children.Add(slider);
        ParameterPanel.Children.Add(panel);
    }

    private Task ApplyFirmwareParameterAsync(string key, JsonNode? value)
    {
        string? id = _runtimeFirmware?["ActivePreset"]?.GetValue<string>();
        if (id == null) return Task.CompletedTask;
        return ApplyFirmwareAsync(id, new JsonObject { [key] = value });
    }

    private async Task ApplyFirmwareAsync(string id, JsonObject parameters)
    {
        if (_applyingFirmware || _runtimeBackend == null || _runtimeDevice == null) return;
        _applyingFirmware = true;
        var backend = _runtimeBackend;
        string key = _runtimeDevice.Key;
        EffectList.IsEnabled = ParameterSection.IsEnabled = false;
        try
        {
            bool success = await Task.Run(() => backend.ApplyFirmwarePreset(key, id, parameters.ToJsonString()));
            if (!ReferenceEquals(_runtimeBackend, backend) || _runtimeDevice?.Key != key) return;
            var device = backend.GetDevices().FirstOrDefault(item => item.Key == key);
            if (device != null) BindRuntime(backend, device);
            if (!success) SetStatus(L("内置灯效应用失败", "Failed to apply built-in effect"));
        }
        catch (Exception ex)
        {
            Logger.WriteLine("[tlr] 内置灯效应用失败 " + ex.Message);
            SetStatus(L("内置灯效应用失败", "Failed to apply built-in effect"));
        }
        finally
        {
            _applyingFirmware = false;
            EffectList.IsEnabled = ParameterSection.IsEnabled = true;
        }
    }

    private void SelectRuntimeSoftwareEffect(string effectId)
    {
        if (!RuntimeFirmware) { ReplaceSelectedEffect(effectId); return; }
        var state = JsonNode.Parse(_runtimeDevice!.StateJson)!.AsObject();
        state["ControlSource"] = "Software";
        _runtimeDevice = _runtimeDevice with { StateJson = state.ToJsonString() };
        _runtimeFirmwareActive = false;
        _runtimeSignature = null;
        _category = FindEffect(effectId)?.Group ?? "all";
        ReplaceSelectedEffect(effectId);
        var actual = _runtimeBackend?.GetDevices().FirstOrDefault(item => item.Key == _runtimeDevice.Key);
        if (actual != null && JsonNode.Parse(actual.StateJson)?["ControlSource"]?.GetValue<string>() == "Firmware")
            BindRuntime(_runtimeBackend!, actual);
        RefreshFirmwareControls();
    }
}
