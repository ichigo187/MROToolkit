using System;
using MROToolkit.Hardware;

namespace MROToolkit.Gpu;

internal sealed record GpuWorkerRequest(string Operation)
{
    public int Value { get; init; }
    public int OtherValue { get; init; }
    public uint FunctionId { get; init; }
    public byte[] Buffer { get; init; }
    public string Arguments { get; init; }
    public string Executable { get; init; }
    public string ExpectedSession { get; init; }
}

internal sealed record GpuWorkerResponse(bool Success, string Error = "")
{
    public string Session { get; init; }
    public string Text { get; init; }
    public int Value { get; init; }
    public int OtherValue { get; init; }
    public int[] Values { get; init; }
    public byte[] Buffer { get; init; }
    public NvidiaControlSnapshot Nvidia { get; init; }
    public LhmGpuSnapshot Telemetry { get; init; }
    public DgpuApplication[] Applications { get; init; }
}

internal sealed record NvidiaControlSnapshot(bool Valid, string Name, bool Available,
    GpuClockOffsetRange Core, GpuClockOffsetRange Memory);

internal sealed record LhmGpuSnapshot(float? Power, float? Temperature, float? Clock,
    float? MemoryClock, int? Load, string LoadName, bool HardwareSeen,
    int MemoryTotal, int MemoryUsed, int SharedTotal, int SharedUsed);
