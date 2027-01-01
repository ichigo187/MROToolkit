using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MROToolkit.Contracts;

namespace PawnIO;

internal sealed class IntelRegisterLimits : IDisposable
{
    private readonly Func<uint, ulong> _read;
    private readonly Action<uint, ulong> _write;
    private readonly Func<string?> _blockReason;
    private readonly Func<string, RegisterState?>? _loadBaseline;
    private readonly Action<string, RegisterState>? _saveBaseline;
    private readonly Dictionary<string, RegisterState> _states = new();
    private readonly HashSet<string> _changed = new();

    internal sealed record RegisterState(uint Address, ulong Mask, ulong Original, ulong Expected, int Minimum, int Maximum, ulong? Previous = null);

    internal IntelRegisterLimits(Func<uint, ulong> read, Action<uint, ulong> write, Func<string?> blockReason,
        Func<string, RegisterState?>? loadBaseline = null, Action<string, RegisterState>? saveBaseline = null)
    {
        _read = read;
        _write = write;
        _blockReason = blockReason;
        _loadBaseline = loadBaseline;
        _saveBaseline = saveBaseline;
    }

    internal bool HasChanges => _changed.Count > 0;

    internal static bool SupportsRatios(int model) => model is
        0x2A or 0x3A or 0x3C or 0x45 or 0x46 or 0x3D or 0x47 or
        0x4E or 0x5E or 0x8E or 0x9E or 0xA5 or 0xA6 or 0xA7 or
        0x8C or 0x8D or 0x97 or 0x9A or 0xB7 or 0xBA or 0xBF;

    internal static bool SupportsSecondaryRatios(int model) => model is 0x97 or 0x9A or 0xB7 or 0xBA or 0xBF;
    internal static bool SupportsLegacyCurrent(int model) => model is 0x3C or 0x3F or 0x45 or 0x46 or 0x3D or 0x47 or 0x4F or 0x56;

    internal CpuTuningOption Probe(string id, int model, bool hybrid) => Locked(() =>
    {
        bool ratios = id is "intel-p-ratio" or "intel-e-ratio";
        bool supported = id switch
        {
            "intel-p-ratio" => SupportsRatios(model),
            "intel-e-ratio" => hybrid && SupportsSecondaryRatios(model),
            "intel-ring-ratio" => SupportsRatios(model),
            "intel-vr-current" => SupportsLegacyCurrent(model),
            _ => false
        };
        string unit = id == "intel-vr-current" ? "A" : "×";
        if (!supported) return new CpuTuningOption(id, id, 0, 0, unit, null, false);

        uint address = id switch
        {
            "intel-p-ratio" => 0x1AD,
            "intel-e-ratio" => 0x650,
            "intel-ring-ratio" => 0x620,
            _ => 0x601
        };
        ulong raw = _read(address);
        ulong mask;
        int minimum;
        int maximum;
        decimal current;
        bool writable;
        if (ratios)
        {
            mask = RatioMask(raw);
            int[] slots = Enumerable.Range(0, 8).Where(index => ((mask >> (index * 8)) & 0xFF) != 0)
                .Select(index => (int)((raw >> (index * 8)) & 0xFF)).ToArray();
            minimum = 8;
            maximum = slots.Max();
            current = maximum;
            writable = (_read(0xCE) & (1UL << 28)) != 0;
        }
        else if (id == "intel-ring-ratio")
        {
            mask = 0x7F;
            minimum = (int)((raw >> 8) & 0x7F);
            maximum = (int)(raw & mask);
            if (minimum < 4 || maximum < minimum || maximum > 83)
                throw new NotSupportedException("Uncore ratio fields are unavailable on this processor.");
            current = maximum;
            writable = true;
        }
        else
        {
            mask = 0x1FFF;
            current = (raw & mask) / 8m;
            minimum = 1;
            maximum = Math.Min(300, (int)current);
            if (maximum < minimum) throw new NotSupportedException("Legacy VR current limit is unavailable.");
            writable = (raw & (1UL << 31)) == 0;
        }

        if (!_states.TryGetValue(id, out RegisterState? state))
        {
            state = new(address, mask, raw, raw, minimum, maximum);
            if (_loadBaseline?.Invoke(id) is { } saved)
            {
                int savedMaximum = ratios
                    ? Enumerable.Range(0, 8).Max(index => (int)((saved.Original >> (index * 8)) & 0xFF))
                    : id == "intel-ring-ratio" ? (int)(saved.Original & 0x7F)
                    : Math.Min(300, (int)((saved.Original & 0x1FFF) / 8));
                if (saved.Address != address || saved.Mask != mask || saved.Minimum != minimum
                    || saved.Maximum != savedMaximum || savedMaximum < minimum || savedMaximum > (id == "intel-vr-current" ? 300 : 83))
                    throw new InvalidOperationException("Saved Intel register baseline is incompatible. Restart Windows before tuning.");
                bool known = ((raw ^ saved.Original) & mask) == 0
                    || ((raw ^ saved.Expected) & mask) == 0
                    || (saved.Previous is ulong previous && ((raw ^ previous) & mask) == 0);
                if (!known) throw Conflict(id);
                state = saved with { Expected = raw };
                if (((raw ^ state.Original) & mask) != 0) _changed.Add(id);
            }
            _states.Add(id, state);
        }
        else
        {
            state = state with { Expected = raw };
            _states[id] = state;
        }
        return new CpuTuningOption(id, id, state.Minimum, state.Maximum, unit, current, writable);
    });

    internal void Apply(string id, int value) => Locked(() =>
    {
        if (!_states.TryGetValue(id, out RegisterState? state)) throw new InvalidOperationException("Refresh Intel controls before applying.");
        if (_blockReason() is string blocked) throw new InvalidOperationException(blocked);
        if (value < state.Minimum || value > state.Maximum) throw new ArgumentOutOfRangeException(nameof(value));
        ulong before = _read(state.Address);
        CheckExpected(id, state, before);
        ulong data;
        if (id is "intel-p-ratio" or "intel-e-ratio")
        {
            if ((_read(0xCE) & (1UL << 28)) == 0) throw new InvalidOperationException("Turbo ratio control is locked.");
            data = BuildRatioCeiling(state.Original, value);
        }
        else if (id == "intel-ring-ratio")
        {
            if (value < (int)((before >> 8) & 0x7F)) throw new InvalidOperationException("The maximum ratio is below the current uncore minimum.");
            data = (ulong)value;
        }
        else
        {
            if ((before & (1UL << 31)) != 0) throw new InvalidOperationException("VR current control is locked.");
            data = (ulong)value * 8;
        }
        WriteVerified(id, state, before, (before & ~state.Mask) | (data & state.Mask));
        return true;
    });

    internal void Restore(string id) => Locked(() =>
    {
        if (!_changed.Contains(id)) return true;
        RegisterState state = _states[id];
        ulong before = _read(state.Address);
        CheckExpected(id, state, before);
        WriteVerified(id, state, before, (before & ~state.Mask) | (state.Original & state.Mask));
        return true;
    });

    internal bool IsChanged(string id) => _changed.Contains(id);

    internal ulong Capture(string id) => Locked(() =>
    {
        RegisterState state = _states[id];
        ulong current = _read(state.Address);
        CheckExpected(id, state, current);
        return current;
    });

    internal void RestoreSnapshot(string id, ulong snapshot) => Locked(() =>
    {
        RegisterState state = _states[id];
        ulong current = _read(state.Address);
        CheckExpected(id, state, current);
        WriteVerified(id, state, current, (current & ~state.Mask) | (snapshot & state.Mask));
        return true;
    });

    private void WriteVerified(string id, RegisterState state, ulong before, ulong desired)
    {
        if (desired == before) return;
        _saveBaseline?.Invoke(id, state with { Expected = desired, Previous = before });
        try
        {
            _write(state.Address, desired);
            if (((_read(state.Address) ^ desired) & state.Mask) != 0)
                throw new InvalidOperationException("Intel register readback did not match the requested value.");
            Thread.Sleep(100);
            if (((_read(state.Address) ^ desired) & state.Mask) != 0)
                throw new InvalidOperationException("Intel register changed after applying.");
        }
        catch (Exception error)
        {
            _changed.Add(id);
            try
            {
                ulong actual = _read(state.Address);
                if (((actual ^ before) & state.Mask) == 0)
                {
                    if (((before ^ state.Original) & state.Mask) == 0) _changed.Remove(id);
                }
                else
                {
                    if (((actual ^ desired) & state.Mask) != 0) throw Conflict(id);
                    if (_blockReason() is string blocked) throw new InvalidOperationException(blocked);
                    _write(state.Address, (actual & ~state.Mask) | (before & state.Mask));
                    if (((_read(state.Address) ^ before) & state.Mask) != 0)
                        throw new InvalidOperationException("Original register value could not be restored.");
                    if (((before ^ state.Original) & state.Mask) == 0) _changed.Remove(id);
                }
            }
            catch (Exception recovery)
            {
                if (recovery.Data.Contains("TuningConflict")) throw;
                throw new InvalidOperationException(error.Message + " Recovery failed: " + recovery.Message, error);
            }
            throw;
        }
        _states[id] = state with { Expected = desired };
        if (((desired ^ state.Original) & state.Mask) == 0) _changed.Remove(id);
        else _changed.Add(id);
    }


    internal static ulong RatioMask(ulong raw)
    {
        ulong mask = 0;
        bool ended = false;
        for (int index = 0; index < 8; index++)
        {
            int ratio = (int)((raw >> (index * 8)) & 0xFF);
            if (ratio == 0) { ended = true; continue; }
            if (ended || ratio < 8 || ratio > 83) throw new NotSupportedException("Unrecognized turbo ratio table layout.");
            mask |= 0xFFUL << (index * 8);
        }
        if (mask == 0) throw new NotSupportedException("Turbo ratio table is empty.");
        return mask;
    }

    internal static ulong BuildRatioCeiling(ulong original, int ceiling)
    {
        if (ceiling < 8 || ceiling > 83) throw new ArgumentOutOfRangeException(nameof(ceiling));
        ulong mask = RatioMask(original);
        ulong result = original;
        for (int index = 0; index < 8; index++)
        {
            int shift = index * 8;
            if (((mask >> shift) & 0xFF) == 0) continue;
            ulong ratio = Math.Min((original >> shift) & 0xFF, (ulong)ceiling);
            result = (result & ~(0xFFUL << shift)) | (ratio << shift);
        }
        return result;
    }

    private static void CheckExpected(string id, RegisterState state, ulong current)
    {
        if (((current ^ state.Expected) & state.Mask) == 0) return;
        throw Conflict(id);
    }

    private static InvalidOperationException Conflict(string id)
    {
        var error = new InvalidOperationException(id + " was changed by another controller. Refresh before applying.");
        error.Data["TuningConflict"] = true;
        return error;
    }

    private T Locked<T>(Func<T> action)
    {
        using var transaction = IntelMsrAccess.Enter();
        if (_blockReason() is string reason) throw new InvalidOperationException(reason);
        return action();
    }

    public void Dispose() { }
}
