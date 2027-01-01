using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Intrinsics.X86;
using System.Runtime.InteropServices;
using System.Text.Json;
using PawnIO;

namespace MROToolkit.Hardware;

internal sealed partial class RuntimeCpuTuning
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemBootEnvironment
    {
        public Guid BootIdentifier;
        public uint FirmwareType;
        public ulong BootFlags;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int informationClass, out SystemBootEnvironment information, int size, out int returned);

    private static readonly Lazy<Guid> IntelBootIdentity = new(() =>
    {
        int status = NtQuerySystemInformation(90, out SystemBootEnvironment environment,
            Marshal.SizeOf<SystemBootEnvironment>(), out _);
        if (status != 0 || environment.BootIdentifier == Guid.Empty)
            throw new InvalidOperationException("Unable to identify the Windows boot session for Intel tuning.");
        return environment.BootIdentifier;
    });

    private sealed record IntelLimitBaseline(Guid Boot, int CpuSignature, IntelRegisterLimits.RegisterState State);

    private static IntelRegisterLimits.RegisterState? LoadIntelLimitBaseline(string id)
    {
        string? json = AppConfig.GetString("cpu_intel_register_baseline_" + id);
        if (string.IsNullOrEmpty(json)) return null;
        IntelLimitBaseline saved = JsonSerializer.Deserialize<IntelLimitBaseline>(json)
            ?? throw new InvalidOperationException("Saved Intel register baseline is invalid. Restart Windows before tuning.");
        return saved.Boot == IntelBootIdentity.Value && saved.CpuSignature == X86Base.CpuId(1, 0).Eax
            ? saved.State : null;
    }

    private static void SaveIntelLimitBaseline(string id, IntelRegisterLimits.RegisterState state)
    {
        var baseline = new IntelLimitBaseline(IntelBootIdentity.Value, X86Base.CpuId(1, 0).Eax, state);
        AppConfig.Set("cpu_intel_register_baseline_" + id, JsonSerializer.Serialize(baseline));
        if (!AppConfig.TryFlush()) throw new InvalidOperationException("Could not save the original Intel register value.");
    }

    private static readonly (string Id, string SaveKey, int Minimum, int Maximum)[] IntelLimitSettings =
    [
        ("intel-p-ratio", "cpu_intel_limit_p_ratio", 8, 83),
        ("intel-e-ratio", "cpu_intel_limit_e_ratio", 8, 83),
        ("intel-ring-ratio", "cpu_intel_limit_ring_ratio", 4, 83),
        ("intel-vr-current", "cpu_intel_limit_vr_current", 1, 300)
    ];

    private static IEnumerable<(string Id, string SaveKey, int Minimum, int Maximum)> IntelSavedSettings =>
        IntelVoltageOptions.Select(setting => (setting.Id, setting.SaveKey, IntelVoltageMinMv, IntelVoltageMaxMv))
            .Concat(IntelLimitSettings);

    private void ProbeIntelRegisterLimits(List<CpuTuningOption> options, List<string> details)
    {
        _intelLimits ??= new IntelRegisterLimits(
            address =>
            {
                ulong[] output = new ulong[1];
                if (!_io.Execute("ioctl_read_msr", new[] { (ulong)address }, output))
                    throw new InvalidOperationException($"Intel MSR 0x{address:X} read failed.");
                return output[0];
            },
            (address, value) =>
            {
                if (!_io.Execute("ioctl_write_msr", new[] { (ulong)address, value }, null))
                    throw new InvalidOperationException($"Intel MSR 0x{address:X} write failed.");
            },
            () => CheckIntelVoltageAvailability(out string blocked) != null ? blocked : null,
            LoadIntelLimitBaseline, SaveIntelLimitBaseline);

        int signature = X86Base.CpuId(1, 0).Eax;
        int model = ((signature >> 4) & 0xF) | ((signature >> 12) & 0xF0);
        bool hybrid = IsHybrid();
        foreach (var setting in IntelLimitSettings)
        {
            try
            {
                CpuTuningOption option = _intelLimits.Probe(setting.Id, model, hybrid);
                if (_intelLimits.IsChanged(setting.Id)) _changed.Add(setting.Id);
                if (_denied.Contains(setting.Id)) option = option with { CanWrite = false };
                options.Add(option);
                details.Add($"{setting.Id}: current={option.Current}, writable={option.CanWrite}");
            }
            catch (Exception error)
            {
                options.Add(new CpuTuningOption(setting.Id, setting.Id, setting.Minimum, setting.Maximum,
                    setting.Id == "intel-vr-current" ? "A" : "×", null, false));
                details.Add(setting.Id + ": " + error.Message);
            }
        }
    }
}
