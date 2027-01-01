using System;
using System.Collections.Generic;

namespace MROToolkit.Hardware;

[Flags]
internal enum ChargerWarning
{
    None = 0,
    PoorConnection = 1,
    Uncertified = 2,
    PowerOffOnly = 4,
    Unsupported = 8
}

internal sealed class TongfangChargerWarningMonitor
{
    private readonly Func<int, byte?> _readByte;
    private readonly Func<long> _tick;
    private readonly object _gate = new();
    private readonly Dictionary<int, long> _lastEvents = new();
    private readonly Dictionary<ChargerWarning, long> _lastWarnings = new();

    internal TongfangChargerWarningMonitor(Func<int, byte?> readByte, Func<long>? tick = null)
    {
        _readByte = readByte ?? throw new ArgumentNullException(nameof(readByte));
        _tick = tick ?? (() => Environment.TickCount64);
    }

    internal static bool IsChargerEvent(int code) => code is 199 or 210;

    internal ChargerWarning Process(int code, bool tongfang, bool ecMode)
    {
        if (!tongfang || !ecMode || !IsChargerEvent(code)) return ChargerWarning.None;
        lock (_gate)
        {
            long now = _tick();
            if (_lastEvents.TryGetValue(code, out long previousEvent) && now - previousEvent < 1000)
                return ChargerWarning.None;
            _lastEvents[code] = now;
            if (_readByte(0x7A5) is not byte status) return ChargerWarning.None;
            ChargerWarning warnings = ChargerWarning.None;
            if (code == 210)
            {
                if ((status & 0x80) != 0) warnings = ChargerWarning.PoorConnection;
            }
            else
            {
                if ((status & 0x10) != 0) warnings |= ChargerWarning.Unsupported;
                if ((status & 0x04) != 0 && _readByte(0x7CC) is byte power)
                    warnings |= (power & 0x06) != 0 ? ChargerWarning.Uncertified : ChargerWarning.PowerOffOnly;
            }
            ChargerWarning result = ChargerWarning.None;
            foreach (ChargerWarning warning in new[] { ChargerWarning.PoorConnection, ChargerWarning.Uncertified,
                ChargerWarning.PowerOffOnly, ChargerWarning.Unsupported })
            {
                if ((warnings & warning) == 0) continue;
                if (_lastWarnings.TryGetValue(warning, out long previousWarning) && now - previousWarning < 30000) continue;
                _lastWarnings[warning] = now;
                result |= warning;
            }
            return result;
        }
    }
}
