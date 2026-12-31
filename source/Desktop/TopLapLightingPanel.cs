using System.Windows;
using System.Windows.Controls;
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
    private LightEditorWindow? _editor;

    private TopLapLightingPanel(Window owner, string topic, string? title, (string Effect, string Name)[]? effects)
    {
        Content = _page;
        _page.LightingTypeBar.Visibility = Visibility.Visible;
        _page.LightingIdleControls.Visibility = _page.LightingOffBatteryToggle.Visibility = Visibility.Collapsed;
        _page.LightingDevicesChanged += Rebuild;
        Unloaded += (_, _) => _editor?.Close();
        Rebuild();

        void Rebuild()
        {
            _editor?.Close();
            _editor = null;
            _page.LightingCardsGrid.Children.Clear();
            string name = title ?? WpfStrings.LightingKeyboard;
            NativeLightingChannel channel;
            if (topic == LightingTopics.Keyboard && TopLapLightingService.SupportsBuiltInKeyboard
                || TopLapLightingService.FindChannel(topic)?.Controlled == true)
            {
                channel = new(topic, name, [], () => null, _ => { }, CustomContent: true);
            }
            else
            {
                var keyboardOwner = owner as OriginalStyleWindow;
                bool white = topic == LightingTopics.Keyboard && (WpfBackend.IsEcWhiteKeyboard || WpfBackend.KeyboardWmiWhite);
                _editor = new LightEditorWindow(topic, name,
                    effects ?? (topic == LightingTopics.Keyboard ? keyboardOwner?.WideKeyboardEffects() : null) ?? [], white);
                _editor.ObservePowerFrom(owner as OriginalStyleWindow);
                _editor.PrepareWideInline();
                _editor.PrepareConsole();
                var editor = _editor;
                channel = new(topic, name, editor.ConsoleEffects, () => editor.ConsoleSelectedEffect,
                    editor.SelectConsoleEffect, SingleZoneColor: editor.ConsoleSingleZoneColor,
                    SingleZoneLayout: editor.ConsoleSingleZoneLayout);
                var body = (UIElement)editor.Content;
                editor.Content = null;
                _page.LightingCardsGrid.Children.Add(body);
            }
            _page.Console?.SetBuiltInChannels([channel], topic, _ => { });
        }
    }
}
