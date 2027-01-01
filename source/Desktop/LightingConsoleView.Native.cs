using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MROToolkit.Desktop.Services;

namespace MROToolkit.Desktop;

public partial class LightingConsoleView
{
    private IReadOnlyList<NativeLightingChannel>? _nativeChannels;
    private NativeLightingChannel? _nativeChannel;
    private Action<string>? _selectNativeTopic;
    private string? _nativeCategory;
    private int[] _nativeKeyIndexes = [];
    internal event Action<string?>? NativeTopicChanged;
    internal string? NativeTopic => _nativeChannel?.Topic;

    internal void MountBuiltInControls(UIElement options, UIElement editors)
    {
        _nativeChannels = [];
        _animationTimer.Interval = TimeSpan.FromMilliseconds(50);
        NativeOptionsHost.Content = options;
        NativeEditorHost.Content = editors;
        EditorColumns.Visibility = Visibility.Collapsed;
        LayersCard.Visibility = Visibility.Collapsed;
        PreviewActions.Visibility = Visibility.Collapsed;
        LayoutPickerPanel.Visibility = Visibility.Collapsed;
        DeviceStatus.Visibility = Visibility.Collapsed;
        Preview.IsHitTestVisible = false;
        PageSubtitle.Text = L("选择灯效并调整参数，设置自动应用", "Choose effects and adjust parameters to apply automatically");
        PreviewBadge.Text = L("MRT 内置控制", "MRT built-in control");
    }

    internal void SetBuiltInChannels(IReadOnlyList<NativeLightingChannel> channels, string? activeTopic, Action<string> selectTopic)
    {
        _nativeChannels = channels;
        _selectNativeTopic = selectTopic;
        _nativeChannel = channels.FirstOrDefault(channel => channel.Topic == activeTopic) ?? channels.FirstOrDefault();
        _nativeCategory = null;
        DeviceTabs.Children.Clear();
        foreach (NativeLightingChannel channel in channels)
        {
            var tab = new RadioButton
            {
                Content = channel.Title, Tag = channel.Topic,
                GroupName = "NativeLighting_" + GetHashCode(),
                Style = (Style)FindResource("DeviceTab"),
                IsChecked = ReferenceEquals(channel, _nativeChannel)
            };
            tab.Checked += (_, _) =>
            {
                _nativeChannel = channel;
                _nativeCategory = null;
                _selectNativeTopic?.Invoke(channel.Topic);
                RefreshNativeChannel();
            };
            DeviceTabs.Children.Add(tab);
        }
        RefreshNativeChannel();
    }

    private void RefreshNativeChannel()
    {
        DetachRuntime();
        _statusTimer.Stop();
        StatusText.Text = "";
        StatusText.Visibility = Visibility.Collapsed;
        EditorColumns.Visibility = LayersCard.Visibility = PreviewActions.Visibility = Visibility.Collapsed;
        NativeEditorHost.Visibility = Visibility.Visible;
        Preview.IsHitTestVisible = false;
        PreviewBadge.Text = L("MRT 内置控制", "MRT built-in control");
        NativeLightingChannel? channel = _nativeChannel;
        _device = DeviceKindForTopic(channel?.Topic);
        Preview.Device = _device;
        if (channel?.CustomContent == true)
        {
            KeyboardPreviewCard.Visibility = EffectColumn.Visibility = Visibility.Collapsed;
            Grid.SetColumnSpan(ControlCard, 3);
            Grid.SetRow(ControlCard, 0);
            NativeTopicChanged?.Invoke(channel.Topic);
            return;
        }
        DeviceStatus.Text = channel?.Title ?? L("等待灯光设备就绪", "Waiting for lighting device");
        bool singleZone = channel?.SingleZoneLayout == true || channel?.SingleZoneColor != null;
        Preview.SingleZone = singleZone;
        KeyboardPreviewCard.Visibility = channel?.SingleZoneColor != null || channel?.Keyboard != null && !singleZone
            ? Visibility.Visible : Visibility.Collapsed;
        UpdateConsoleLayout();
        if (singleZone)
        {
            Preview.KeyboardLayoutId = "tongfang-ansi-101";
            _frame = new Color[1];
            PreviewTitle.Text = L("键盘预览", "Keyboard preview");
            PreviewSubtitle.Text = L("· 单分区设置", "· Single-zone settings");
        }
        if (channel?.Keyboard is { } keyboard)
        {
            _layoutId = keyboard.CustomKeyNames.Count <= 90 ? "tongfang-gm5-ansi-85" : "tongfang-ansi-101";
            Preview.KeyboardLayoutId = _layoutId;
            var keys = keyboard.CustomKeyNames.Select((name, index) => (name, index))
                .ToDictionary(key => key.name, key => key.index, StringComparer.OrdinalIgnoreCase);
            _nativeKeyIndexes = KeyboardLayoutLibrary.Get(_layoutId).Leds
                .Select(led => keys.TryGetValue(led.Id, out int index)
                    ? index : keys.TryGetValue(NativeKeyAlias(led.Id), out index) ? index : -1).ToArray();
            _frame = new Color[Preview.SegmentCount];
            PreviewTitle.Text = L("键盘预览", "Keyboard preview");
            PreviewSubtitle.Text = L("· 本地渲染帧", "· Local rendered frame");
        }
        CategoryPanel.Children.Clear();
        string[] categories = channel?.Effects.Select(effect => effect.Category).Distinct().ToArray() ?? [];
        CategoryPanel.Visibility = channel?.Topic == LightingTopics.Keyboard && !singleZone && categories.Length > 1
            ? Visibility.Visible : Visibility.Collapsed;
        if (categories.Length > 1)
        {
            AddNativeCategory(null, L("全部", "All"));
            foreach (string category in categories) AddNativeCategory(category, category);
        }
        BuildNativeEffects();
        bool whiteKeyboard = channel?.Topic == LightingTopics.Keyboard && singleZone && channel.Effects.Count == 0;
        EffectColumn.Visibility = whiteKeyboard ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumnSpan(ControlCard, whiteKeyboard ? 3 : 1);
        if (whiteKeyboard) Grid.SetRow(ControlCard, 0);
        else if (KeyboardPreviewCard.Visibility != Visibility.Visible) Grid.SetColumnSpan(ControlCard, 3);
        UpdateNativeFrame();
        NativeTopicChanged?.Invoke(channel?.Topic);
    }

    private static string NativeKeyAlias(string id) => id switch
    {
        "Tilde" => "Grave", "D1" => "1", "D2" => "2", "D3" => "3", "D4" => "4", "D5" => "5",
        "D6" => "6", "D7" => "7", "D8" => "8", "D9" => "9", "D0" => "0", "Equal" => "Equals",
        "NumDiv" => "NumpadDiv", "NumMul" => "NumpadMul", "NumMinus" => "NumpadMinus",
        "Num7" => "Numpad7", "Num8" => "Numpad8", "Num9" => "Numpad9", "NumPlus" => "NumpadPlus",
        "Num4" => "Numpad4", "Num5" => "Numpad5", "Num6" => "Numpad6", "Num1" => "Numpad1",
        "Num2" => "Numpad2", "Num3" => "Numpad3", "NumEnter" => "NumpadEnter", "WinL" => "Windows",
        "AltR" => "AltGr", "Copilot" => "CopilotKey", "Up" => "ArrowUp", "Down" => "ArrowDown",
        "Left" => "ArrowLeft", "Right" => "ArrowRight", "Num0" => "Numpad0", "NumDot" => "NumpadDecimal",
        "ScreenCapture" => "FnLockCam", _ => id
    };

    private void AddNativeCategory(string? category, string title)
    {
        var button = new ToggleButton
        {
            Content = title, Style = (Style)FindResource("CategoryChip"),
            IsChecked = category == _nativeCategory
        };
        button.Click += (_, _) => { _nativeCategory = category; RefreshNativeChannel(); };
        CategoryPanel.Children.Add(button);
    }

    private void BuildNativeEffects()
    {
        EffectList.Children.Clear();
        NativeLightingEffect[] effects = _nativeChannel?.Effects
            .Where(effect => _nativeCategory == null || effect.Category == _nativeCategory).ToArray() ?? [];
        GalleryCount.Text = effects.Length.ToString();
        string? selected = _nativeChannel?.SelectedEffect();
        foreach (NativeLightingEffect effect in effects)
        {
            var row = new RadioButton
            {
                Content = BuildNativeEffectContent(effect), Tag = effect.Id,
                GroupName = "NativeEffect_" + GetHashCode(),
                IsChecked = selected == effect.Id,
                Style = (Style)FindResource("EffectCard")
            };
            row.Margin = new Thickness(3);
            row.MinHeight = 58;
            row.Checked += (_, _) => _nativeChannel?.SelectEffect(effect.Id);
            EffectList.Children.Add(row);
        }
        if (effects.Length == 0)
            EffectList.Children.Add(new TextBlock
            {
                Text = L("当前通道提供亮度或电源调节", "This channel provides brightness or power controls"),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8)
            });
    }

    private Grid BuildNativeEffectContent(NativeLightingEffect effect)
    {
        string id = effect.Id.Split(':')[0] switch
        {
            "Single" or "9" => "static-solid",
            "Breathing" or "0" => "breathing",
            "Rainbow" or "Manual" or "Mix" => "rainbow",
            "Wave" or "1" or "18" => "wave",
            "2" or "23" => "sparkle",
            "3" => "reactive-key",
            "4" => "vortex",
            "5" => "lightning",
            "6" => "fire",
            "7" or "8" => "rain",
            "10" or "19" => "ripple",
            "11" => "audio-viz",
            "Impact" => "ripple",
            "Raindrop" => "rain",
            "Flash" => "sparkle",
            _ => Catalog.FirstOrDefault(item => effect.Name.Contains(item.Name, StringComparison.Ordinal))?.Id ?? "flow"
        };
        EffectItem item = Catalog.First(entry => entry.Id == id);
        return BuildEffectContent(item with { Name = effect.Name, Desc = "" });
    }

    private void UpdateNativeFrame()
    {
        if (_nativeChannel?.SingleZoneColor is { } readColor)
        {
            _frame[0] = readColor();
            Preview.SetFrame(_frame);
            PreviewState.Text = L("设置预览", "Settings preview");
            PreviewState.ToolTip = L("显示设置的颜色与亮度，设备灯效以实际显示为准",
                "Shows the configured color and brightness. Effects are rendered by the device.");
            UpdateAnimationState();
            return;
        }
        PreviewState.ToolTip = null;
        if (_nativeChannel?.Keyboard is not { } keyboard) { _animationTimer.Stop(); return; }
        bool available = keyboard.TryCaptureLocalFrame(out System.Drawing.Color[] colors);
        double brightness = keyboard.KbPowerOn ? Math.Clamp(keyboard.Brightness, 0, 100) / 100.0 : 0;
        for (int i = 0; i < _frame.Length; i++)
        {
            int index = i < _nativeKeyIndexes.Length ? _nativeKeyIndexes[i] : -1;
            System.Drawing.Color color = available && index >= 0 && index < colors.Length ? colors[index] : System.Drawing.Color.Black;
            _frame[i] = Color.FromRgb((byte)(color.R * brightness), (byte)(color.G * brightness), (byte)(color.B * brightness));
        }
        PreviewState.Text = !keyboard.KbPowerOn ? L("灯光已关闭", "Light off")
            : available ? L("实时预览", "Live preview") : L("设备灯效 · 无可读取的预览帧", "Device effect · preview frame unavailable");
        Preview.SetFrame(_frame);
        UpdateAnimationState();
    }
}
