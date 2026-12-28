using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DrawingColor = System.Drawing.Color;

namespace MROToolkit.Desktop;

public partial class ColorPickerPanel : UserControl
{
    private readonly ColorSelectionSurface _spectrum = new(false);
    private readonly ColorSelectionSurface _brightness = new(true, horizontalBar: true);
    private readonly Popup _popup;
    private readonly Action<Color> _accept;
    private double _hue;
    private double _saturation;
    private double _value;
    private bool _syncing = true;
    private DrawingColor _current;

    internal static void Open(Button anchor, Color initial, Action<Color> accept)
    {
        var popup = new Popup
        {
            PlacementTarget = anchor, Placement = PlacementMode.Left,
            AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade
        };
        var panel = new ColorPickerPanel(popup, initial, accept);
        popup.Child = panel;
        popup.Opened += (_, _) => panel._spectrum.Focus();
        popup.Closed += (_, _) => popup.Child = null;
        popup.IsOpen = true;
    }

    private ColorPickerPanel(Popup popup, Color initial, Action<Color> accept)
    {
        _popup = popup;
        _accept = accept;
        InitializeComponent();
        BrightnessHost.Children.Add(_brightness);
        SpectrumHost.Children.Add(_spectrum);
        _spectrum.Selected += (x, y) =>
        {
            _hue = x * 360;
            _saturation = 1 - y;
            ApplySpectrum();
        };
        _brightness.Selected += (x, _) =>
        {
            _value = x;
            ApplySpectrum();
        };
        SetColor(DrawingColor.FromArgb(initial.R, initial.G, initial.B));
    }

    private void ApplySpectrum()
    {
        Color color = ColorSelectionSurface.FromHsv(_hue, _saturation, _value);
        RefreshFields(DrawingColor.FromArgb(color.R, color.G, color.B), null);
    }

    private void SetColor(DrawingColor color, TextBox? editing = null)
    {
        double max = Math.Max(color.R, Math.Max(color.G, color.B));
        double min = Math.Min(color.R, Math.Min(color.G, color.B));
        if (max != min) _hue = color.GetHue();
        _saturation = max == 0 ? 0 : (max - min) / max;
        _value = max / 255;
        RefreshFields(color, editing);
    }

    private void RefreshFields(DrawingColor color, TextBox? editing)
    {
        _current = color;
        _syncing = true;
        if (editing != HexBox) HexBox.Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        if (editing != RedBox) RedBox.Text = color.R.ToString();
        if (editing != GreenBox) GreenBox.Text = color.G.ToString();
        if (editing != BlueBox) BlueBox.Text = color.B.ToString();
        _syncing = false;
        AcceptButton.IsEnabled = true;
        Preview.Background = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        _spectrum.UpdateSelection(_hue, _saturation, _value);
        _brightness.UpdateSelection(_hue, _saturation, _value);
    }

    private void Channel_Changed(object sender, TextChangedEventArgs e)
    {
        if (_syncing) return;
        if (byte.TryParse(RedBox.Text, out byte red) && byte.TryParse(GreenBox.Text, out byte green)
            && byte.TryParse(BlueBox.Text, out byte blue))
            SetColor(DrawingColor.FromArgb(red, green, blue), (TextBox)sender);
        else
            AcceptButton.IsEnabled = false;
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncing) return;
        string text = HexBox.Text.Trim();
        if (text.StartsWith('#')) text = text[1..];
        if (text.Length == 6 && int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
            SetColor(DrawingColor.FromArgb(255, DrawingColor.FromArgb(rgb)), HexBox);
        else
            AcceptButton.IsEnabled = false;
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        _popup.IsOpen = false;
        _accept(Color.FromRgb(_current.R, _current.G, _current.B));
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _popup.IsOpen = false;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape)
        {
            _popup.IsOpen = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && e.OriginalSource is not Button)
        {
            if (AcceptButton.IsEnabled) Accept_Click(this, e);
            e.Handled = true;
        }
    }
}
