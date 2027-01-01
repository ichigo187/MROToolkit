using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MROToolkit.Desktop.Pages;
using MROToolkit.Desktop.Services;
using MROToolkit.Desktop.Resources;

namespace MROToolkit.Desktop;

internal sealed class TopLapLightingPanel : UserControl
{
    internal static void ShowWindow(Window owner, string topic = LightingTopics.Keyboard, string? title = null,
        (string Effect, string Name)[]? effects = null)
    {
        var window = new Window
        {
            Title = title ?? WpfStrings.L("灯光控制", "Lighting control"),
            Content = new TopLapLightingPanel(owner, topic, title, effects), Owner = owner,
            Width = 1100, Height = 780, MinWidth = 860, MinHeight = 560,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        window.SetResourceReference(BackgroundProperty, "WindowBgBrush");
        window.SetResourceReference(ForegroundProperty, "TextBrush");
        window.ShowDialog();
    }

    private readonly LightingPageView _page = new();
    private readonly Window _ownerWindow;
    private readonly string _topic;
    private readonly string? _title;
    private readonly (string Effect, string Name)[]? _effects;
    private LightEditorWindow? _editor;
    private HidKeyboardWindow? _hidEditor;

    private TopLapLightingPanel(Window owner, string topic, string? title, (string Effect, string Name)[]? effects)
    {
        _ownerWindow = owner;
        _topic = topic;
        _title = title;
        _effects = effects;
        Content = _page;
        _page.HideLegacyIdleControls = true;
        _page.LightingTypeBar.Visibility = topic == LightingTopics.Keyboard ? Visibility.Visible : Visibility.Collapsed;
        _page.LightingIdleControls.Visibility = _page.LightingOffBatteryToggle.Visibility = Visibility.Collapsed;
        _page.LightingDevicesChanged += Rebuild;
        Unloaded += (_, _) => ReleaseEditors();
        Rebuild();
    }

    private void ReleaseEditors()
    {
        _editor?.Close();
        _editor = null;
        _hidEditor?.Close();
        _hidEditor = null;
    }

    private void Rebuild()
    {
        ReleaseEditors();
        _page.LightingCardsGrid.Children.Clear();
        string name = _title ?? WpfStrings.LightingKeyboard;
        NativeLightingChannel channel;
        if (IsRuntimeTopic())
        {
            _page.LightingCardsGrid.Children.Add(BuildKeyboardCard(new TextBlock
            {
                Text = WpfStrings.L("等待灯光设备就绪", "Waiting for lighting device"),
                Margin = new Thickness(8)
            }));
            channel = new(_topic, name, [], () => null, _ => { }, CustomContent: true);
        }
        else if (_topic == LightingTopics.Keyboard && WpfBackend.KeyboardLightHardwareAutonomous)
        {
            FrameworkElement timeout = (_ownerWindow as OriginalStyleWindow)?.CreateWhiteKeyboardTimeoutControl() ?? new Border();
            Border card = BuildKeyboardCard(timeout);
            card.Style = null;
            card.Padding = new Thickness(0);
            card.Background = Brushes.Transparent;
            _page.LightingCardsGrid.Children.Add(card);
            channel = new(_topic, name, [], () => null, _ => { }, SingleZoneLayout: true);
        }
        else if (_topic == LightingTopics.Keyboard && MainWindow.WideIsHidKeyboard())
        {
            channel = BuildHidKeyboard(name);
        }
        else
        {
            channel = BuildEditor(name);
        }
        _page.Console?.SetBuiltInChannels([channel], _topic, _ => { });
    }

    private bool IsRuntimeTopic() =>
        (_topic == LightingTopics.Keyboard
            && (TopLapLightingService.SupportsBuiltInKeyboard || TopLapLightingService.OwnsKeyboard))
        || TopLapLightingService.FindChannel(_topic)?.Controlled == true;

    private NativeLightingChannel BuildHidKeyboard(string name)
    {
        PerKeyRgbView? view = PerKeyRgbView.Attach();
        if (view == null)
        {
            _page.LightingCardsGrid.Children.Add(BuildKeyboardCard(new TextBlock
            {
                Text = WpfStrings.L("等待键盘连接", "Waiting for keyboard connection"),
                Margin = new Thickness(8)
            }));
            return new(_topic, name, [], () => null, _ => { });
        }
        var editor = new HidKeyboardWindow(view);
        _hidEditor = editor;
        editor.ObservePowerFrom(_ownerWindow as OriginalStyleWindow);
        editor.PrepareWideInline();
        editor.PrepareConsole();
        UIElement? content = editor.Content as UIElement;
        editor.Content = null;
        _page.LightingCardsGrid.Children.Add(BuildKeyboardCard(content ?? new StackPanel()));
        return new(_topic, name, editor.ConsoleEffects, () => editor.ConsoleSelectedEffect,
            editor.SelectConsoleEffect, view);
    }

    private NativeLightingChannel BuildEditor(string name)
    {
        var keyboardOwner = _ownerWindow as OriginalStyleWindow;
        var effectList = _effects
            ?? (_topic == LightingTopics.Keyboard ? keyboardOwner?.WideKeyboardEffects() : null)
            ?? [];
        bool white = _topic == LightingTopics.Keyboard && MainWindow.WideIsWhiteBacklightKeyboard();
        var editor = new LightEditorWindow(_topic, name, effectList, white,
            (applyTopic, applyEffect, applyLight, applySpeed, applyColor, applyOn) =>
                keyboardOwner != null
                    ? keyboardOwner.WideApplyLightAsync(applyTopic, applyEffect, applyLight, applySpeed, applyColor, applyOn)
                    : Task.FromResult(false));
        _editor = editor;
        editor.ObservePowerFrom(keyboardOwner);
        editor.PrepareWideInline();
        editor.PrepareConsole();
        UIElement editorContent = (UIElement)editor.Content;
        editor.Content = null;
        _page.LightingCardsGrid.Children.Add(BuildEditorCard(_topic, name, editorContent, editor, white));
        return new(_topic, name, editor.ConsoleEffects, () => editor.ConsoleSelectedEffect,
            editor.SelectConsoleEffect, SingleZoneColor: editor.ConsoleSingleZoneColor,
            SingleZoneLayout: editor.ConsoleSingleZoneLayout);
    }

    private Border BuildEditorCard(string topic, string title, UIElement editorContent,
        LightEditorWindow editor, bool whiteBacklightOnly)
    {
        CheckBox power = new()
        {
            Style = (Style)FindResource("HeaderSwitch"),
            IsChecked = editor.PowerOn,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        editor.BindPowerIndicator(power);
        power.Click += (_, _) => editor.SetPower(power.IsChecked == true);
        StackPanel header = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        header.Children.Add(new TextBlock
        {
            Text = title,
            Style = (Style)FindResource("SectionTitle"),
            VerticalAlignment = VerticalAlignment.Center
        });
        header.Children.Add(power);
        if (editor.CreateKeyboardLogoSwitch() is { } logoSwitch)
            header.Children.Add(logoSwitch);
        if (topic == LightingTopics.Keyboard && !whiteBacklightOnly && WpfBackend.SupportsFirmwareWelcome)
        {
            Button welcome = new()
            {
                Content = "固件灯效存档",
                Style = (Style)FindResource("GhostButton"),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            welcome.Click += (_, _) => FirmwareArchiveWindow.Open(welcome);
            header.Children.Add(welcome);
        }
        Grid layout = new();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(header, 0);
        layout.Children.Add(header);
        Grid.SetRow(editorContent, 1);
        layout.Children.Add(editorContent);
        if (string.Equals(topic, "Keyboard/Ctrl", StringComparison.Ordinal) && WpfBackend.KeyboardKindOverride != "four")
        {
            TextBlock hint = new()
            {
                Text = whiteBacklightOnly
                    ? WpfStrings.L("白色背光键盘", "White backlit keyboard")
                    : WpfStrings.L("单分区键盘", "Single-zone keyboard"),
                Style = (Style)FindResource("MutedText"),
                Margin = new Thickness(6, 0, 6, 2)
            };
            Grid.SetRow(hint, 2);
            layout.Children.Add(hint);
        }
        return new Border
        {
            Style = (Style)FindResource("Card"),
            Margin = new Thickness(0, 0, 0, 10),
            Child = layout
        };
    }

    private Border BuildKeyboardCard(UIElement editableBody) => new()
    {
        Style = (Style)FindResource("Card"),
        Margin = new Thickness(0, 0, 0, 10),
        Child = editableBody
    };
}
