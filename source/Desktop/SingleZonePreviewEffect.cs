using TopLapRgb.Core;
using MROToolkit.Contracts;

namespace MROToolkit.Desktop;

/// <summary>单分区灯效的界面模拟，每帧仅生成一个颜色。</summary>
internal sealed class SingleZonePreviewEffect(string id) : LightEffect
{
    private static readonly string[] BreathColors = ["#FFFFFF", "#FF0000", "#00FF00", "#0000FF"];
    private static readonly string ManualColors = string.Join(',', LightChannelSettings.DefaultManualIndexes.Select(index =>
        $"#{LightChannelSettings.ManualPalette[index - 1] & 0xFFFFFF:X6}"));
    private RgbColor _color = new(255, 255, 255);
    private RgbColor[] _palette = [];
    private double _interval = 5;

    public override string Id => id;
    public override string Name => id switch
    {
        "single-breathing" => "呼吸",
        "single-manual" => "轮播",
        _ => "彩虹"
    };
    public override string MinCap => "1zone";
    public override IReadOnlyList<ParamDef> Schema => id switch
    {
        "single-breathing" => [new("color", "呼吸颜色", ParamKind.Enum, "色彩", BreathColors[0], Options: BreathColors)],
        "single-manual" =>
        [
            new("palette", "轮播颜色", ParamKind.Palette, "色彩", ManualColors, 6, 6, 1),
            new("interval", "间隔", ParamKind.Slider, "轮播", "5", 2, 10, 1)
        ],
        _ => []
    };

    public override void Configure(ParamReader parameters)
    {
        if (id == "single-breathing") _color = RgbColor.FromHex(parameters.GetString("color"));
        if (id != "single-manual") return;
        _palette = parameters.GetString("palette").Split(',').Select(RgbColor.FromHex).ToArray();
        _interval = Math.Clamp(parameters.GetFloat("interval"), 2, 10);
    }

    public override void Render(Span<RgbColor> frame, EffectContext context)
    {
        frame.Fill(Sample(id, context.Time, _color, _palette, _interval));
    }

    internal static RgbColor Sample(string effect, double time, RgbColor primary, ReadOnlySpan<RgbColor> palette, double interval)
    {
        RgbColor color;
        if (effect == "single-breathing")
        {
            float level = (float)(0.5 - 0.5 * Math.Cos(time * Math.Tau / 3));
            color = RgbColor.Scale(primary, level);
        }
        else if (effect == "single-manual")
        {
            color = palette.Length == 0 ? new RgbColor(0, 0, 0)
                : palette[(int)(time / Math.Max(0.001, interval) % palette.Length)];
        }
        else
        {
            double phase = time / 6 % 1 * 6;
            double secondary = 1 - Math.Abs(phase % 2 - 1);
            byte channel = (byte)Math.Round(secondary * 255);
            color = (int)phase switch
            {
                0 => new(255, channel, 0), 1 => new(channel, 255, 0),
                2 => new(0, 255, channel), 3 => new(0, channel, 255),
                4 => new(channel, 0, 255), _ => new(255, 0, channel)
            };
        }
        return color;
    }
}
