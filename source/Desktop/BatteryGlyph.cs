using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MROToolkit.Desktop;

/// <summary>按电量与充电状态选择 Miuix 电池图标。</summary>
internal static class BatteryGlyph
{
    internal static void Apply(TextBlock glyph, int percent)
    {
        bool charging = System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus
            .HasFlag(System.Windows.Forms.BatteryChargeStatus.Charging);
        string key = percent is < 0 or > 100
            ? "BatteryUnknownIcon"
            : "Battery" + (charging ? "Charging" : "Normal")
                + Math.Clamp((percent + 9) / 10 * 10, 10, 100) + "Icon";
        if (glyph.Inlines.FirstInline is InlineUIContainer existing && existing.Child is Path current
            && current.Data == Application.Current.Resources[key]) return;
        Path icon = new()
        {
            Data = (Geometry)Application.Current.Resources[key],
            Width = glyph.FontSize,
            Height = glyph.FontSize,
            Stretch = Stretch.Uniform
        };
        icon.SetBinding(Shape.FillProperty, new Binding(nameof(TextBlock.Foreground)) { Source = glyph });
        glyph.Inlines.Clear();
        glyph.Inlines.Add(new InlineUIContainer(icon) { BaselineAlignment = BaselineAlignment.Center });
    }
}
