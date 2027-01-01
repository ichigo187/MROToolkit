using System;
using System.Collections.Generic;
using System.Linq;

namespace MROToolkit.Monitoring;

public static class OverlayLayout
{
    public static readonly string[] DefaultGroups = ["fps", "gpu", "vram", "cpu", "ram", "network", "battery", "clock"];

    public static int[] Items(string group) => group switch
    {
        "fps" => [1 << 17, 1 << 23, 1 << 18, 1 << 19],
        "cpu" => [32, 1, 2, 16, 4, 8],
        "gpu" => [4096, 128, 256, 2048, 512, 1024],
        "ram" => [64], "vram" => [8192],
        "network" => [1 << 21, 1 << 22],
        "battery" => [16384], "clock" => [1 << 20], _ => []
    };

    public static string[] NormalizeGroups(string order)
    {
        var known = DefaultGroups.ToHashSet(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (string group in (order ?? "").Split(','))
            if (known.Remove(group)) result.Add(group);
        result.AddRange(DefaultGroups.Where(known.Contains));
        return result.ToArray();
    }

    public static string[][] Rows(string layout, string order, int legacyGroupsPerRow = 1)
    {
        if (string.IsNullOrWhiteSpace(layout))
            return NormalizeGroups(order).Chunk(Math.Clamp(legacyGroupsPerRow, 1, DefaultGroups.Length)).ToArray();
        var available = DefaultGroups.ToHashSet(StringComparer.Ordinal);
        var rows = new List<string[]>();
        foreach (string row in layout.Split(';'))
        {
            string[] groups = row.Split(',').Where(available.Remove).ToArray();
            if (groups.Length > 0) rows.Add(groups);
        }
        rows.AddRange(NormalizeGroups(order).Where(available.Contains).Select(group => new[] { group }));
        return rows.ToArray();
    }

    /// <summary>插入位置采用移动前的行与列索引，移出后的空行自动移除。</summary>
    public static string[][] MoveGroup(string[][] layout, string group, int row, int position, bool newRow)
    {
        var rows = layout.Select(items => items.ToList()).ToList();
        int sourceRow = rows.FindIndex(items => items.Contains(group));
        if (sourceRow < 0 || row < 0 || row > rows.Count || !newRow && row == rows.Count) return layout;
        int sourcePosition = rows[sourceRow].IndexOf(group);
        if (!newRow && (position < 0 || position > rows[row].Count)) return layout;
        rows[sourceRow].RemoveAt(sourcePosition);
        if (newRow) rows.Insert(row, [group]);
        else
        {
            if (sourceRow == row && sourcePosition < position) position--;
            rows[row].Insert(position, group);
        }
        return rows.Where(items => items.Count > 0).Select(items => items.ToArray()).ToArray();
    }

    public static string SerializeRows(string[][] rows) => string.Join(";", rows.Select(row => string.Join(",", row)));
}
