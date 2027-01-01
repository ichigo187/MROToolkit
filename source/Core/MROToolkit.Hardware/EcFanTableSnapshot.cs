using System;
using System.Collections.Generic;

namespace MROToolkit.Hardware;

/// <summary>已成功下发的 16 点表快照。读取失败返回未知，GPU 表可单独排除。</summary>
internal sealed class EcFanTableSnapshot
{
    private readonly int[] _cpuAddresses;
    private readonly byte[] _cpuValues;
    private readonly int[] _allAddresses;
    private readonly byte[] _allValues;

    internal EcFanTableSnapshot(byte[] cpuUp, byte[] cpuDown, byte[] cpuDuty,
        byte[]? gpuUp, byte[]? gpuDown, byte[]? gpuDuty, int maxDuty, int control)
    {
        var cpu = new List<EcVerifyStep>(51);
        var gpu = new List<EcVerifyStep>(45);
        for (int i = 0; i < 16; i++)
        {
            cpu.Add(new EcVerifyStep(0xF00 + i, cpuUp[i]));
            cpu.Add(new EcVerifyStep(0xF10 + i, cpuDown[i]));
            cpu.Add(new EcVerifyStep(0xF20 + i, cpuDuty[i]));
            if (gpuUp != null && gpuDown != null && gpuDuty != null)
            {
                gpu.Add(new EcVerifyStep(0xF30 + i, gpuUp[i]));
                gpu.Add(new EcVerifyStep(0xF40 + i, gpuDown[i]));
                if (i < 13) gpu.Add(new EcVerifyStep(0xF50 + i, gpuDuty[i]));
            }
        }
        EcVerifyStep[] controls =
        {
            new(0xF5D, maxDuty), new(0xF5E, maxDuty), new(0xF5F, control)
        };
        EcVerifyStep[] cpuControls = gpu.Count == 0 ? controls : new[]
        {
            new EcVerifyStep(0xF5D, cpuDuty[15]), new EcVerifyStep(0xF5E, cpuDuty[15]),
            new EcVerifyStep(0xF5F, Math.Max(160, (int)cpuDuty[15]))
        };
        var cpuChecks = new List<EcVerifyStep>(cpu);
        cpuChecks.AddRange(cpuControls);
        var allChecks = new List<EcVerifyStep>(cpu);
        allChecks.AddRange(gpu);
        allChecks.AddRange(controls);
        _cpuAddresses = cpuChecks.ConvertAll(step => step.Address).ToArray();
        _cpuValues = cpuChecks.ConvertAll(step => (byte)step.Expected).ToArray();
        _allAddresses = allChecks.ConvertAll(step => step.Address).ToArray();
        _allValues = allChecks.ConvertAll(step => (byte)step.Expected).ToArray();
    }

    internal bool? MatchesBatch(Func<int[], byte[]?> read, bool includeGpu)
    {
        int[] addresses = includeGpu ? _allAddresses : _cpuAddresses;
        byte[] expected = includeGpu ? _allValues : _cpuValues;
        byte[]? current = read(addresses);
        if (current == null || current.Length != expected.Length) return null;
        return current.AsSpan().SequenceEqual(expected);
    }
}
