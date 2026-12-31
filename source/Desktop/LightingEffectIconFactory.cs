using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MROToolkit.Desktop;

/// <summary>TopLapRGB 灯效图标的 WPF 映射，图形取自其内置的 Lucide 图标集。</summary>
internal static class LightingEffectIconFactory
{
    private readonly record struct Circle(double X, double Y, double Radius, bool Filled = false);
    private readonly record struct Box(double X, double Y, double Width, double Height, double Radius);
    private sealed record Glyph(string[] Paths, Circle[]? Circles = null, Box[]? Boxes = null);

    private static readonly Dictionary<string, Glyph> Glyphs = new(StringComparer.Ordinal)
    {
        ["static"] = new(
            ["M12 22a1 1 0 0 1 0-20a10 9 0 0 1 10 9a5 5 0 0 1-5 5h-2.25a1.75 1.75 0 0 0-1.4 2.8l.3.4a1.75 1.75 0 0 1-1.4 2.8z"],
            [new(13.5, 6.5, 0.5, true), new(17.5, 10.5, 0.5, true), new(6.5, 12.5, 0.5, true), new(8.5, 7.5, 0.5, true)]),
        ["breathing"] = new(
            ["M12.8 19.6A2 2 0 1 0 14 16H2m15.5-8a2.5 2.5 0 1 1 2 4H2m7.8-7.6A2 2 0 1 1 11 8H2"]),
        ["color-cycle"] = new(
            ["M22 17a10 10 0 0 0-20 0", "M6 17a6 6 0 0 1 12 0", "M10 17a2 2 0 0 1 4 0"]),
        ["aurora"] = new([], [new(15, 9, 7), new(9, 15, 7)]),
        ["wave"] = new(
            ["M2 6c.6.5 1.2 1 2.5 1C7 7 7 5 9.5 5c2.6 0 2.4 2 5 2c2.5 0 2.5-2 5-2c1.3 0 1.9.5 2.5 1M2 12c.6.5 1.2 1 2.5 1c2.5 0 2.5-2 5-2c2.6 0 2.4 2 5 2c2.5 0 2.5-2 5-2c1.3 0 1.9.5 2.5 1M2 18c.6.5 1.2 1 2.5 1c2.5 0 2.5-2 5-2c2.6 0 2.4 2 5 2c2.5 0 2.5-2 5-2c1.3 0 1.9.5 2.5 1"]),
        ["vortex"] = new(["M21 4H3m15 4H6m13 4H9m7 4h-6m1 4H9"]),
        ["marquee"] = new(["m18 8l4 4l-4 4M2 12h20M6 8l-4 4l4 4"]),
        ["scan"] = new(["M3 7V5a2 2 0 0 1 2-2h2m10 0h2a2 2 0 0 1 2 2v2m0 10v2a2 2 0 0 1-2 2h-2M7 21H5a2 2 0 0 1-2-2v-2m4-5h10"]),
        ["rain"] = new(["M4 14.899A7 7 0 1 1 15.71 8h1.79a4.5 4.5 0 0 1 2.5 8.242M16 14v6m-8-6v6m4-4v6"]),
        ["sparkle"] = new(
            ["M11.017 2.814a1 1 0 0 1 1.966 0l1.051 5.558a2 2 0 0 0 1.594 1.594l5.558 1.051a1 1 0 0 1 0 1.966l-5.558 1.051a2 2 0 0 0-1.594 1.594l-1.051 5.558a1 1 0 0 1-1.966 0l-1.051-5.558a2 2 0 0 0-1.594-1.594l-5.558-1.051a1 1 0 0 1 0-1.966l5.558-1.051a2 2 0 0 0 1.594-1.594zM20 2v4m2-2h-4"],
            [new(4, 20, 2)]),
        ["fire"] = new(["M12 3q1 4 4 6.5t3 5.5a1 1 0 0 1-14 0a5 5 0 0 1 1-3a1 1 0 0 0 5 0c0-2-1.5-3-1.5-5q0-2 2.5-4"]),
        ["lightning"] = new(["M6 16.326A7 7 0 1 1 15.71 8h1.79a4.5 4.5 0 0 1 .5 8.973", "m13 12l-3 5h4l-3 5"]),
        ["ripple"] = new(
            ["M16.247 7.761a6 6 0 0 1 0 8.478m2.828-11.306a10 10 0 0 1 0 14.134m-14.15 0a10 10 0 0 1 0-14.134m2.828 11.306a6 6 0 0 1 0-8.478"],
            [new(12, 12, 2)]),
        ["reactive"] = new(
            ["M10 8h.01M12 12h.01M14 8h.01M16 12h.01M18 8h.01M6 8h.01M7 16h10m-9-4h.01"],
            null, [new(2, 4, 20, 16, 2)]),
        ["heatmap"] = new(
            ["M3 9h18M3 15h18M9 3v18m6-18v18"],
            null, [new(3, 3, 18, 18, 2)]),
        ["screen-ambient"] = new(
            ["M8 21h8m-4-4v4"],
            null, [new(2, 3, 20, 14, 2)]),
        ["audio-viz"] = new(["M2 10v3m4-7v11m4-14v18m4-13v7m4-10v13m4-8v3"]),
        ["meteor"] = new(
            ["M20.341 6.484A10 10 0 0 1 10.266 21.85m-6.607-4.334A10 10 0 0 1 13.74 2.152"],
            [new(12, 12, 3), new(19, 5, 2), new(5, 19, 2)]),
        ["power"] = new(["M12 2v10", "M18.36 5.64a9 9 0 1 1-12.73 0"])
    };

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["static-solid"] = "static",
        ["static-gradient"] = "color-cycle",
        ["static-zone"] = "heatmap",
        ["rainbow"] = "color-cycle",
        ["flow"] = "aurora",
        ["reactive-key"] = "reactive",
        ["reactive-zone"] = "reactive",
        ["beam"] = "scan",
        ["custom-paint"] = "static"
    };

    public static Viewbox Create(string id, Brush foreground, double size = 20)
    {
        string lookup = Aliases.GetValueOrDefault(id, id);
        Glyph glyph = Glyphs.GetValueOrDefault(lookup) ?? Glyphs["static"];
        var canvas = new Canvas { Width = 24, Height = 24 };
        foreach (string pathText in glyph.Paths)
        {
            try
            {
                var path = new Path
                {
                    Data = Geometry.Parse(pathText),
                    Fill = null,
                    Stroke = foreground,
                    StrokeThickness = 2,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    IsHitTestVisible = false
                };
                canvas.Children.Add(path);
            }
            catch
            {
                // 单个图标路径无法解析时保留其余路径，列表仍可正常显示。
            }
        }
        foreach (Circle circle in glyph.Circles ?? [])
        {
            var ellipse = new Ellipse
            {
                Width = circle.Radius * 2,
                Height = circle.Radius * 2,
                Fill = circle.Filled ? foreground : null,
                Stroke = circle.Filled ? null : foreground,
                StrokeThickness = circle.Filled ? 0 : 2,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(ellipse, circle.X - circle.Radius);
            Canvas.SetTop(ellipse, circle.Y - circle.Radius);
            canvas.Children.Add(ellipse);
        }
        foreach (Box box in glyph.Boxes ?? [])
        {
            var rectangle = new Rectangle
            {
                Width = box.Width,
                Height = box.Height,
                RadiusX = box.Radius,
                RadiusY = box.Radius,
                Fill = null,
                Stroke = foreground,
                StrokeThickness = 2,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(rectangle, box.X);
            Canvas.SetTop(rectangle, box.Y);
            canvas.Children.Add(rectangle);
        }
        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Child = canvas,
            IsHitTestVisible = false
        };
    }
}
