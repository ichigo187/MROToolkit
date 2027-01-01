using System;
using System.Threading;
using System.Collections.Concurrent;

namespace MROToolkit.Hardware;

/// <summary>记录灯光控制归属，转发已接管通道的参数并阻止旧键盘通道写入。</summary>
internal static class ExternalLightingControl
{
    private static readonly ConcurrentDictionary<string, byte> Channels = new(StringComparer.Ordinal);
    private static int _active;
    internal static bool Active => Volatile.Read(ref _active) != 0;
    internal static void SetActive(bool active) => Volatile.Write(ref _active, active ? 1 : 0);
    internal static Func<bool, int, bool>? ApplyState { get; set; }
    internal static Func<ExternalLightRequest, bool>? ApplyChannel { get; set; }
    internal static bool OwnsChannel(string topic) => Channels.ContainsKey(topic);
    internal static void SetChannel(string topic, bool controlled)
    {
        if (controlled) Channels[topic] = 0;
        else Channels.TryRemove(topic, out _);
    }
    internal static void ClearChannels() => Channels.Clear();
    internal static bool Blocks(ushort vendor, ushort product, ushort usagePage) => Active
        && vendor == 0x048D && usagePage == 0xFF03
        && (HidKeyboardScoring.IsPerKeyKeyboard(product) || product == 0xCE00);
}

internal readonly record struct ExternalLightRequest(string Topic, string? Effect = null, bool? Power = null,
    int? Brightness = null, int? Speed = null, int? ColorArgb = null);
