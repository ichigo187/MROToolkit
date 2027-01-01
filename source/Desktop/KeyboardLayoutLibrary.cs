using System.Reflection;
using System.IO;
using System.Text.Json;

namespace MROToolkit.Desktop;

internal sealed class KeyboardLayoutDefinition
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string CoordOrigin { get; init; } = "topLeft";
    public double Width { get; init; } = 1;
    public double Height { get; init; } = 1;
    public List<KeyboardLayoutLed> Leds { get; init; } = [];
}

internal sealed class KeyboardLayoutLed
{
    public int Index { get; init; }
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    public int Zone { get; init; }
}

/// <summary>读取 TopLapRGB 的布局定义，键位坐标与键帽文本均保持原样。</summary>
internal static class KeyboardLayoutLibrary
{
    private static readonly Dictionary<string, KeyboardLayoutDefinition> RuntimeLayouts = new(StringComparer.Ordinal);
    internal static void RegisterRuntime(KeyboardLayoutDefinition layout) => RuntimeLayouts[layout.Id] = layout;
    private static readonly string[] ResourceIds =
    [
        "tongfang-ansi-101",
        "tongfang-gm5-ansi-85"
    ];

    private static readonly Lazy<IReadOnlyList<KeyboardLayoutDefinition>> Loaded = new(Load);

    public static IReadOnlyList<KeyboardLayoutDefinition> All => Loaded.Value;

    public static KeyboardLayoutDefinition Get(string id) =>
        RuntimeLayouts.GetValueOrDefault(id) ?? All.FirstOrDefault(layout => string.Equals(layout.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? All.First();

    private static IReadOnlyList<KeyboardLayoutDefinition> Load()
    {
        Assembly assembly = typeof(KeyboardLayoutLibrary).Assembly;
        var result = new List<KeyboardLayoutDefinition>();
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        foreach (string id in ResourceIds)
        {
            using Stream? stream = assembly.GetManifestResourceStream("MROToolkit.KeyboardLayouts." + id + ".json");
            if (stream == null) continue;
            KeyboardLayoutDefinition? layout = JsonSerializer.Deserialize<KeyboardLayoutDefinition>(stream, options);
            if (layout is not null && layout.Leds.Count > 0) result.Add(layout);
        }
        return result;
    }
}
