using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace MROToolkit.Desktop;

internal enum LightingDeviceKind
{
    Keyboard,
    Lightbar,
    Logo,
    Hinge,
    Sync
}

/// <summary>灯光预览画布：固定设计尺寸由外层 Viewbox 缩放，使用键盘布局定义绘制键帽。</summary>
internal sealed class LightingDevicePreview : FrameworkElement
{
    private sealed record Segment(Rect Bounds, string? Label, int Row, int Column);

    private const double DesignWidth = 680;
    private const double DesignHeight = 250;
    private readonly List<Segment> _segments = new();
    private LightingDeviceKind _device = LightingDeviceKind.Keyboard;
    private KeyboardLayoutDefinition _layout = KeyboardLayoutLibrary.Get("tongfang-ansi-101");
    private string _layoutId = "tongfang-ansi-101";
    private Color[] _frame = [];
    private bool _singleZone;

    public bool SingleZone
    {
        get => _singleZone;
        set { _singleZone = value; InvalidateVisual(); }
    }

    public LightingDevicePreview()
    {
        Loaded += (_, _) =>
        {
            AppTheme.ThemeChanged -= OnThemeChanged;
            AppTheme.ThemeChanged += OnThemeChanged;
        };
        Unloaded += (_, _) => AppTheme.ThemeChanged -= OnThemeChanged;
        BuildSegments();
    }

    private HashSet<int>? _selectionMask;
    private bool _editingSelection;

    public HashSet<int>? SelectionMask
    {
        get => _selectionMask;
        set { _selectionMask = value; InvalidateVisual(); }
    }

    public bool EditingSelection
    {
        get => _editingSelection;
        set { _editingSelection = value; InvalidateVisual(); }
    }

    public event Action<int, int, int>? SegmentPressed;

    public LightingDeviceKind Device
    {
        get => _device;
        set
        {
            if (_device == value) return;
            _device = value;
            BuildSegments();
            InvalidateVisual();
        }
    }

    public int SegmentCount => _segments.Count;

    public string KeyboardLayoutId
    {
        get => _layoutId;
        set
        {
            string next = string.IsNullOrWhiteSpace(value) ? "tongfang-ansi-101" : value;
            if (string.Equals(_layoutId, next, StringComparison.OrdinalIgnoreCase)
                && ReferenceEquals(_layout, KeyboardLayoutLibrary.Get(next))) return;
            _layoutId = next;
            _layout = KeyboardLayoutLibrary.Get(next);
            if (_device == LightingDeviceKind.Keyboard) BuildSegments();
            InvalidateVisual();
        }
    }

    public void SetFrame(Color[] frame)
    {
        _frame = frame;
        InvalidateVisual();
    }

    public (int Row, int Column) CellAt(int index) =>
        index >= 0 && index < _segments.Count
            ? (_segments[index].Row, _segments[index].Column)
            : (0, 0);

    public (double X, double Y) NormalizedAt(int index)
    {
        if (index < 0 || index >= _segments.Count) return (0.5, 0.5);
        Rect bounds = _segments[index].Bounds;
        return ((bounds.Left + bounds.Width / 2) / DesignWidth,
            (bounds.Top + bounds.Height / 2) / DesignHeight);
    }

    public TopLapRgb.Core.LedPoint[] EffectPoints()
    {
        if (_device == LightingDeviceKind.Keyboard)
        {
            if (_singleZone)
                return [new(0, "keyboard", "Keyboard", 0.5f, 0.5f, 1, 1, 0)];
            string json = System.Text.Json.JsonSerializer.Serialize(_layout);
            return TopLapRgb.Core.KeyboardLayout.FromJson(json).Leds;
        }
        return [];
    }

    public float EffectAspect => _device == LightingDeviceKind.Keyboard
        ? (float)(_layout.Width / _layout.Height) : SegmentCount;

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (_device != LightingDeviceKind.Keyboard) return;
        Brush board = ResourceBrush("LightingPreviewBoardBrush", "#0A0E14");
        Brush line = ResourceBrush("LightingPreviewLineBrush", "#1F2C3D");
        bool dark = AppTheme.IsDark;
        var linePen = new Pen(line, 1);
        drawingContext.DrawRoundedRectangle(board, linePen,
            new Rect(0.5, 0.5, DesignWidth - 1, DesignHeight - 1), 16, 16);

        for (int i = 0; i < _segments.Count; i++)
        {
            Segment segment = _segments[i];
            int frameIndex = _singleZone ? 0 : i;
            bool hasFrame = frameIndex < _frame.Length && _frame[frameIndex].A != 0;
            Color color = hasFrame ? _frame[frameIndex]
                : dark ? Color.FromRgb(30, 38, 52) : Color.FromRgb(224, 232, 237);
            // TopLapRGB KeyboardCanvas.drawBoard 的亮度透明度与文字对比度规则。
            double lit = hasFrame ? 0.14 + 0.86 * Math.Max(color.R, Math.Max(color.G, color.B)) / 255.0 : 0.35;
            if (_editingSelection && _selectionMask is not null && !_selectionMask.Contains(i))
            {
                double dim = dark ? 0.82 : 0.78;
                color = Color.FromRgb(
                    (byte)Math.Round(color.R * (1 - dim) + (dark ? 30 : 224) * dim),
                    (byte)Math.Round(color.G * (1 - dim) + (dark ? 38 : 232) * dim),
                    (byte)Math.Round(color.B * (1 - dim) + (dark ? 52 : 237) * dim));
                lit = 0.55;
            }
            var fill = new SolidColorBrush(Color.FromArgb(
                (byte)Math.Round(lit * 255), color.R, color.G, color.B));
            var outline = new Pen(new SolidColorBrush(dark
                ? Color.FromArgb(20, 255, 255, 255)
                : Color.FromArgb(20, 32, 39, 56)), Math.Max(1, segment.Bounds.Width * 0.012));
            double radius = Math.Min(segment.Bounds.Width, segment.Bounds.Height) * 0.2;
            drawingContext.DrawRoundedRectangle(fill, outline, segment.Bounds, radius, radius);
            if (_editingSelection && (_selectionMask is null || _selectionMask.Contains(i)))
            {
                var selectedPen = new Pen(new SolidColorBrush(dark
                    ? Color.FromArgb(217, 220, 242, 248) : Color.FromArgb(166, 36, 64, 74)), 1.5);
                Rect inset = segment.Bounds;
                inset.Inflate(-1.5, -1.5);
                drawingContext.DrawRoundedRectangle(null, selectedPen, inset, Math.Max(2, radius - 1), Math.Max(2, radius - 1));
            }
            double luma = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B;
            Brush labelBrush = new SolidColorBrush(lit > 0.55 && luma > 152
                ? Color.FromArgb(189, 28, 36, 48)
                : Color.FromArgb(219, 244, 248, 252));
            if (segment.Label is { Length: > 0 } label)
            {
                double size = Math.Max(6, Math.Min(label.Length <= 2 ? 11 : 8, segment.Bounds.Height * 0.44));
                var formatted = new FormattedText(label, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, labelBrush,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip)
                {
                    MaxTextWidth = Math.Max(1, segment.Bounds.Width - 4),
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis
                };
                drawingContext.DrawText(formatted,
                    new Point(segment.Bounds.Left + Math.Max(0, (segment.Bounds.Width - formatted.Width) / 2),
                        segment.Bounds.Top + Math.Max(0, (segment.Bounds.Height - formatted.Height) / 2)));
            }
        }

    }

    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Point point = e.GetPosition(this);
        for (int i = 0; i < _segments.Count; i++)
        {
            if (!_segments[i].Bounds.Contains(point)) continue;
            SegmentPressed?.Invoke(_singleZone ? 0 : i, _segments[i].Row, _segments[i].Column);
            e.Handled = true;
            return;
        }
    }

    private void BuildSegments()
    {
        _segments.Clear();
        if (_device == LightingDeviceKind.Keyboard) BuildKeyboard();
    }

    private void BuildKeyboard()
    {
        KeyboardLayoutDefinition layout = _layout;
        if (layout.Leds.Count == 0) return;
        const double padding = 4;
        double scale = Math.Min((DesignWidth - padding * 2) / layout.Width,
            (DesignHeight - padding * 2) / layout.Height);
        double offsetX = (DesignWidth - layout.Width * scale) / 2;
        double offsetY = (DesignHeight - layout.Height * scale) / 2;
        double rowHeight = Math.Max(0.001, layout.Height / 6);
        foreach (KeyboardLayoutLed led in layout.Leds)
        {
            var bounds = new Rect(
                offsetX + led.X * scale,
                offsetY + led.Y * scale,
                led.Width * scale,
                led.Height * scale);
            int row = (int)Math.Round(led.Y / rowHeight);
            _segments.Add(new Segment(bounds, led.Label, row, led.Index));
        }
    }

    private Brush ResourceBrush(string key, string fallback)
    {
        if (TryFindResource(key) is Brush brush) return brush;
        return (Brush)new BrushConverter().ConvertFromString(fallback)!;
    }

    private void OnThemeChanged() => InvalidateVisual();
}
