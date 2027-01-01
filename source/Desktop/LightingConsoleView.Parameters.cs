using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TopLapRgb.Core;

namespace MROToolkit.Desktop;

public partial class LightingConsoleView
{
    private bool _buildingParameters;

    private void BuildParameters()
    {
        if (_buildingParameters) return;
        _buildingParameters = true;
        try
        {
            PopulateParameters();
        }
        finally
        {
            _buildingParameters = false;
        }
    }

    private void PopulateParameters()
    {
        ParameterPanel.Children.Clear();
        PreviewLayer layer = CurrentLayer;
        var schema = RuntimeNative ? NativeParameterSchema() : layer.Effect.Schema;
        var visible = schema.Where(parameter => parameter.VisibleWhen is null
            || parameter.VisibleWhen.Values.Contains(layer.Parameters.GetValueOrDefault(parameter.VisibleWhen.Key, "")));
        foreach (IGrouping<string, ParamDef> group in visible.GroupBy(parameter => parameter.Group))
        {
            ParameterPanel.Children.Add(new TextBlock
            {
                Text = group.Key, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4)
            });
            foreach (ParamDef parameter in group)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(new TextBlock { Text = parameter.Label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                FrameworkElement editor = CreateParameterEditor(layer, parameter);
                Grid.SetColumn(editor, 1);
                row.Children.Add(editor);
                ParameterPanel.Children.Add(row);
            }
        }
        if (layer.Effect.Id == "custom-paint") BuildPaintTools(layer);
    }

    private FrameworkElement CreateParameterEditor(PreviewLayer layer, ParamDef parameter)
    {
        string value = layer.Parameters.GetValueOrDefault(parameter.Key, parameter.Default);
        switch (parameter.Kind)
        {
            case ParamKind.Enum:
                if (layer.Effect.Id == "single-breathing" && parameter.Key == "color")
                    return CreatePrimaryColorEditor(layer, parameter.Key, value, parameter.Options);
                var options = new ListBox { Tag = Math.Max(1, parameter.Options?.Length ?? 0) };
                options.SetResourceReference(StyleProperty, "InlineChoices");
                foreach (string option in parameter.Options ?? [])
                    options.Items.Add(new ListBoxItem { Content = OptionLabel(option), Tag = option, ToolTip = OptionLabel(option) });
                options.SelectedIndex = Array.IndexOf(parameter.Options ?? [], value);
                options.SizeChanged += ChoiceSelector_SizeChanged;
                options.SelectionChanged += (_, _) =>
                {
                    if (_loading || _buildingParameters || options.SelectedItem is not ListBoxItem { Tag: string selected }
                        || layer.Parameters.GetValueOrDefault(parameter.Key) == selected) return;
                    SetParameter(layer, parameter.Key, selected);
                    if (layer.Effect.Schema.Any(definition => definition.VisibleWhen?.Key == parameter.Key))
                        BuildParameters();
                };
                return options;
            case ParamKind.Bool:
                var toggle = new CheckBox { IsChecked = value is "true" or "True" or "1" };
                toggle.SetResourceReference(StyleProperty, "CompactToggleSwitch");
                toggle.Click += (_, _) => SetParameter(layer, parameter.Key, toggle.IsChecked == true ? "true" : "false");
                return toggle;
            case ParamKind.Color:
                return parameter.Label == "主色"
                    ? CreatePrimaryColorEditor(layer, parameter.Key, value)
                    : CreateColorEditor(layer, parameter.Key, value);
            case ParamKind.Palette:
                return CreatePaletteEditor(layer, parameter, value);
            default:
                return CreateSliderEditor(layer, parameter, value);
        }
    }

    private void ChoiceSelector_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not ListBox choices || choices.Items.Count == 0) return;
        int fit = Math.Max(1, (int)((e.NewSize.Width - choices.Padding.Left - choices.Padding.Right) / 66));
        int rows = (int)Math.Ceiling((double)choices.Items.Count / fit);
        choices.Tag = (int)Math.Ceiling((double)choices.Items.Count / rows);
    }

    private FrameworkElement CreateSliderEditor(PreviewLayer layer, ParamDef parameter, string raw)
    {
        double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value);
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        var slider = new Slider
        {
            Minimum = parameter.Min, Maximum = parameter.Max,
            TickFrequency = parameter.Step, IsSnapToTickEnabled = true, Value = value, VerticalAlignment = VerticalAlignment.Center
        };
        slider.SetResourceReference(StyleProperty, "RoundSlider");
        var number = new TextBlock { Text = FormatParameter(parameter.Key, value), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(number, 1);
        slider.ValueChanged += (_, _) =>
        {
            if (_loading || _buildingParameters) return;
            number.Text = FormatParameter(parameter.Key, slider.Value);
            SetParameter(layer, parameter.Key, slider.Value.ToString("0.####", CultureInfo.InvariantCulture));
        };
        row.Children.Add(slider);
        row.Children.Add(number);
        return row;
    }

    private static string FormatParameter(string key, double value) => key switch
    {
        "direction" or "angle" => $"{value:0}°",
        "speed" or "decaySpeed" => $"{value:0.0}×",
        _ => value.ToString("0.##", CultureInfo.InvariantCulture)
    };

    private FrameworkElement CreatePrimaryColorEditor(PreviewLayer layer, string key, string value, string[]? fixedColors = null)
    {
        var panel = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        string[] presets = fixedColors ?? ["#FFFFFF", "#FF4040", "#FF9900", "#FFD740", "#38D996", "#3399FF", "#A56BFF"];
        foreach (string preset in presets)
        {
            var swatch = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(HexColor(preset))
            };
            var button = new Button { Content = swatch, ToolTip = preset, Margin = new Thickness(0, 0, 5, 4) };
            button.SetResourceReference(StyleProperty, "SwatchButton");
            if (string.Equals(value, preset, StringComparison.OrdinalIgnoreCase))
            {
                button.SetResourceReference(Button.BorderBrushProperty, "AccentBrush");
                button.BorderThickness = new Thickness(2);
            }
            button.Click += (_, _) =>
            {
                SetParameter(layer, key, preset);
                BuildParameters();
            };
            panel.Children.Add(button);
        }
        if (fixedColors != null) return panel;
        var custom = new Button
        {
            Content = L("自定义", "Custom"), ToolTip = value.ToUpperInvariant(),
            Margin = new Thickness(0, 0, 0, 4), Padding = new Thickness(10, 4, 10, 4)
        };
        custom.SetResourceReference(StyleProperty, "FlatButton");
        var customContent = new StackPanel { Orientation = Orientation.Horizontal };
        customContent.Children.Add(new Border
        {
            Width = 18, Height = 18, CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(HexColor(value)),
            Margin = new Thickness(0, 0, 6, 0)
        });
        customContent.Children.Add(new TextBlock { Text = L("自定义", "Custom"), VerticalAlignment = VerticalAlignment.Center });
        custom.Content = customContent;
        custom.Click += (_, _) => ColorPickerPanel.Open(custom, HexColor(value), color =>
        {
            SetParameter(layer, key, $"#{color.R:X2}{color.G:X2}{color.B:X2}");
            BuildParameters();
        });
        panel.Children.Add(custom);
        return panel;
    }

    private FrameworkElement CreateColorEditor(PreviewLayer layer, string key, string value)
    {
        RgbColor parsed = RgbColor.FromHex(value);
        var chip = new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromArgb(parsed.A, parsed.R, parsed.G, parsed.B)),
            BorderThickness = new Thickness(1)
        };
        chip.SetResourceReference(Border.BorderBrushProperty, "LightingPreviewLineBrush");
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(chip);
        content.Children.Add(new TextBlock { Text = parsed.A == 0 ? L("透明", "Transparent") : value.ToUpperInvariant(), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
        var button = new Button { Content = content, HorizontalContentAlignment = HorizontalAlignment.Left };
        button.SetResourceReference(StyleProperty, "FlatButton");
        button.Click += (_, _) => ColorPickerPanel.Open(button, Color.FromRgb(parsed.R, parsed.G, parsed.B), color =>
        {
            SetParameter(layer, key, $"#{color.R:X2}{color.G:X2}{color.B:X2}");
            BuildParameters();
        });
        if (key != "bgColor") return button;
        var panel = new DockPanel();
        var clear = MakeButton(L("透明", "Clear"), L("将底色设为透明", "Use a transparent background"), () =>
        {
            SetParameter(layer, key, "#00000000");
            BuildParameters();
        });
        clear.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(clear, Dock.Right);
        panel.Children.Add(clear);
        panel.Children.Add(button);
        return panel;
    }

    private FrameworkElement CreatePaletteEditor(PreviewLayer layer, ParamDef parameter, string raw)
    {
        List<string> colors = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var panel = new WrapPanel();
        for (int index = 0; index < colors.Count; index++)
        {
            int colorIndex = index;
            RgbColor parsed = RgbColor.FromHex(colors[index]);
            var chip = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromRgb(parsed.R, parsed.G, parsed.B)) };
            var button = new Button { Content = chip, ToolTip = colors[index] };
            button.SetResourceReference(StyleProperty, "SwatchButton");
            button.Click += (_, _) => ColorPickerPanel.Open(button, Color.FromRgb(parsed.R, parsed.G, parsed.B), color =>
            {
                colors[colorIndex] = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
                SetParameter(layer, parameter.Key, string.Join(',', colors));
                BuildParameters();
            });
            panel.Children.Add(button);
        }
        Button add = MakeButton("＋", L("添加颜色", "Add color"), () =>
        {
            colors.Add("#FFFFFF");
            SetParameter(layer, parameter.Key, string.Join(',', colors));
            BuildParameters();
        });
        add.IsEnabled = colors.Count < parameter.Max;
        Button remove = MakeButton("－", L("移除最后一种颜色", "Remove last color"), () =>
        {
            colors.RemoveAt(colors.Count - 1);
            SetParameter(layer, parameter.Key, string.Join(',', colors));
            BuildParameters();
        });
        remove.IsEnabled = colors.Count > parameter.Min;
        foreach (Button action in new[] { add, remove })
        {
            action.Margin = new Thickness(0, 0, 4, 4);
            action.Padding = new Thickness(5, 3, 5, 3);
            panel.Children.Add(action);
        }
        return panel;
    }

    private void SetParameter(PreviewLayer layer, string key, string value)
    {
        layer.Parameters[key] = value;
        layer.Dirty = true;
        UpdatePreview();
    }

    private void BuildPaintTools(PreviewLayer layer)
    {
        var row = new WrapPanel();
        var brush = new Button { Content = L("画笔颜色", "Brush color") };
        brush.SetResourceReference(StyleProperty, "FlatButton");
        brush.Click += (_, _) => ColorPickerPanel.Open(brush, _brushColor, color => _brushColor = color);
        row.Children.Add(brush);
        row.Children.Add(MakeButton(L("清空涂色", "Clear paint"), L("清空当前图层的涂色", "Clear painted keys"), () =>
        {
            layer.Painted.Clear();
            layer.Dirty = true;
            UpdatePreview();
        }));
        ParameterPanel.Children.Add(row);
    }

    private static string OptionLabel(string option) => option switch
    {
        "single" => L("单色", "Single"), "dual" => L("双色", "Dual"), "multi" => L("多色", "Multicolor"),
        "cloud" => L("云雾", "Cloud"), "drift" => L("漂移", "Drift"), "matrix" => L("矩阵", "Matrix"),
        "linear" => L("线性", "Linear"), "rotate" => L("旋转", "Rotate"), "expand" => L("扩散", "Expand"),
        "sync" => L("同步", "Sync"), "stagger" => L("交错", "Stagger"),
        "diagonal" => L("斜向", "Diagonal"), "column" => L("纵向", "Column"),
        "laser" => L("激光", "Laser"), "diffuse" => L("漫射", "Diffuse"),
        "stack" => L("叠加", "Stack"), "reset" => L("重新触发", "Reset"),
        "neighbor" => L("邻近", "Neighbor"), "zone" => L("分区", "Zone"),
        "spiral" => L("螺旋", "Spiral"), "bars" => L("柱状", "Bars"), "mirror" => L("镜像", "Mirror"),
        "edge" => L("边缘", "Edge"), "average" => L("平均", "Average"), "focus" => L("焦点", "Focus"),
        "rainbow" => L("彩虹", "Rainbow"), "circle" => L("圆形", "Circle"),
        "square" => L("方形", "Square"), "diamond" => L("菱形", "Diamond"),
        "oneway" => L("单向", "One way"), "bounce" => L("往返", "Bounce"),
        "collide" => L("碰撞", "Collide"), "interleave" => L("交错", "Interleave"),
        "row" => L("逐行", "Row"), "col" => L("逐列", "Column"), "border" => L("外框", "Border"),
        "snake" => L("蛇形", "Snake"), "rings" => L("环形", "Rings"), "sheet" => L("整片", "Sheet"),
        "drop" => L("雨滴", "Drops"), "splash" => L("溅落", "Splash"), "rising" => L("上升", "Rising"),
        "twinkle" => L("闪烁", "Twinkle"), "firefly" => L("萤火", "Firefly"), "burst" => L("爆发", "Burst"),
        "ember" => L("余烬", "Ember"), "storm" => L("风暴", "Storm"), "volley" => L("齐射", "Volley"),
        "cross" => L("十字", "Cross"), "beat" => L("节拍", "Beat"),
        _ => option
    };
}
