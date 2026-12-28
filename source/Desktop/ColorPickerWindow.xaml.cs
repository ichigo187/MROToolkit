using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using MROToolkit.Desktop.Resources;
namespace MROToolkit.Desktop;

public partial class ColorPickerWindow : Window
{
    internal static IReadOnlyList<System.Drawing.Color> PresetColors { get; } =
        Array.AsReadOnly(LightChannelSettings.ManualPalette
            .Select(System.Drawing.Color.FromArgb).ToArray());

    public System.Drawing.Color? Result { get; private set; }

    public int? PresetIndex { get; private set; }

    private readonly Color _initial;

    public ColorPickerWindow(System.Drawing.Color initial)
    {
        InitializeComponent();
        _initial = Color.FromRgb(initial.R, initial.G, initial.B);
        for (int i = 0; i < PresetColors.Count; i++)
        {
            System.Drawing.Color color = PresetColors[i];
            int index = i;
            Button button = new()
            {
                Style = (Style)FindResource("GhostButton"),
                Width = 28, Height = 28,
                Margin = new Thickness(3),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(
                    color.A, color.R, color.G, color.B)),
                ToolTip = $"#{color.R:X2}{color.G:X2}{color.B:X2}"
            };
            button.Click += (_, _) =>
            {
                Result = PresetColors[index];
                PresetIndex = index + 1;
                DialogResult = true;
            };
            PresetGrid.Children.Add(button);
        }
        StatusText.Text = WpfStrings.L("当前 ", "Current ") + $"#{initial.R:X2}{initial.G:X2}{initial.B:X2}";
    }

    private void Custom_Click(object sender, RoutedEventArgs e)
    {
        ColorPickerPanel.Open((Button)sender, _initial, color =>
        {
            Result = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
            PresetIndex = null;
            DialogResult = true;
        });
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

}
