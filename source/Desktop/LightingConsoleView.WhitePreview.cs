using System.Windows;
using System.Windows.Controls;

namespace MROToolkit.Desktop;

public partial class LightingConsoleView
{
    private string? _builtWhitePreview;

    private void BuildWhitePreview()
    {
        if (_builtWhitePreview == _whitePreview) return;
        _builtWhitePreview = _whitePreview;
        bool readOnly = _whitePreview == "white-xingyao";
        bool ip3 = _whitePreview == "white-ip3";
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = readOnly ? L("星耀白光 · 只读", "Xingyao white · Read-only")
                : ip3 ? L("IP3 白光键盘", "IP3 white keyboard") : L("白光键盘", "White keyboard"),
            FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10)
        });
        if (readOnly)
        {
            panel.Children.Add(new TextBlock
            {
                Text = L("背光由硬件控制，软件无法控制开关和亮度。请使用键盘快捷键调节。",
                    "Hardware controls backlight power and brightness. Use the keyboard shortcuts to adjust them."),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });
            panel.Children.Add(new TextBlock { Text = L("自动关灯", "Automatic light off"), Margin = new Thickness(0, 0, 0, 6) });
            var timeout = new ComboBox { Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
            timeout.SetResourceReference(StyleProperty, "RoundCombo");
            foreach (string value in new[] { L("关闭", "Off"), "10 s", "15 s", "30 s", "60 s" }) timeout.Items.Add(value);
            timeout.SelectedIndex = 0;
            panel.Children.Add(timeout);
        }
        else
        {
            var power = new CheckBox { Content = L("键盘灯", "Keyboard light"), IsChecked = true, Margin = new Thickness(0, 0, 0, 10) };
            power.SetResourceReference(StyleProperty, "CompactToggleSwitch");
            panel.Children.Add(power);
            var brightness = new Grid();
            brightness.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            brightness.ColumnDefinitions.Add(new ColumnDefinition());
            brightness.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            brightness.Children.Add(new TextBlock { Text = L("亮度", "Brightness"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) });
            var slider = new Slider { Minimum = 1, Maximum = 2, Value = 2, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 0, 16, 0) };
            slider.SetResourceReference(StyleProperty, "RoundSlider");
            Grid.SetColumn(slider, 1);
            brightness.Children.Add(slider);
            var level = new TextBlock { Text = "2/2", VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(level, 2);
            brightness.Children.Add(level);
            slider.ValueChanged += (_, _) => level.Text = $"{slider.Value:0}/2";
            power.Click += (_, _) => brightness.IsEnabled = power.IsChecked == true;
            panel.Children.Add(brightness);
            if (ip3)
            {
                var alwaysOn = new CheckBox { Content = L("键盘背光常亮", "Keep keyboard backlight on"), Margin = new Thickness(0, 12, 0, 0) };
                alwaysOn.SetResourceReference(StyleProperty, "CompactToggleSwitch");
                panel.Children.Add(alwaysOn);
            }
        }
        WhitePreviewHost.Content = panel;
    }
}
