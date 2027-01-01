using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Linq;
using MROToolkit.Gpu.NVidia;
using MROToolkit.Hardware;

namespace MROToolkit.Gpu;

/// <summary>显卡隔离进程入口，只运行显卡请求协议，不启动应用和硬件控制服务。</summary>
public static class GpuWorkerRuntime
{
    internal static bool IsWorker { get; private set; }
    internal static bool IsNativeWorker { get; private set; }
    internal static int ParentProcessId { get; private set; }

    public static int Run(string[] args)
    {
        if (args.Length != 4 || args[0] is not ("--gpu-native" or "--gpu-smi")
            || string.IsNullOrWhiteSpace(args[1]) || args[1] != Path.GetFileName(args[1])
            || !Guid.TryParseExact(args[2], "N", out _) || !int.TryParse(args[3], out int parent)) return 2;
        IsWorker = true;
        IsNativeWorker = args[0] == "--gpu-native";
        ParentProcessId = parent;
        LhmMonitor monitor = null;
        NvidiaGpuControl nvidia = null;
        try
        {
            using var parentProcess = Process.GetProcessById(parent);
            try
            {
                parentProcess.Exited += (_, _) => Environment.Exit(0);
                parentProcess.EnableRaisingEvents = true;
                if (parentProcess.HasExited) return 0;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // 无权订阅父进程退出时，生命周期仍由父进程持有的 Job Object 管理。
            }
            using var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.InOut);
            pipe.Connect(5000);
            using var reader = new StreamReader(pipe, new UTF8Encoding(false));
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
            writer.WriteLine("MRT_GPU_1 " + args[2]);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                GpuWorkerResponse response;
                try
                {
                    var request = JsonSerializer.Deserialize<GpuWorkerRequest>(line)
                        ?? throw new InvalidDataException("Empty GPU request.");
                    if (request.Operation == "ping") response = new(true) { Value = Environment.ProcessId };
                    else if (!IsNativeWorker) response = HandleSmi(request);
                    else if (request.Operation is "lhm-read" or "lhm-release") response = HandleTelemetry(request, ref monitor);
                    else response = HandleControl(request, ref nvidia);
                }
                catch (Exception ex)
                {
                    writer.WriteLine(JsonSerializer.Serialize(new GpuWorkerResponse(false, ex.GetBaseException().Message) { Session = args[2] }));
                    return 1;
                }
                writer.WriteLine(JsonSerializer.Serialize(response with { Session = args[2] }));
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("GPU worker startup or transport failed: " + ex.GetType().Name + " " + ex.Message);
            return 1;
        }
        finally
        {
            monitor?.Dispose();
            nvidia?.Dispose();
        }
    }

    private static GpuWorkerResponse HandleSmi(GpuWorkerRequest request)
    {
        if (request.Operation != "smi") return new(false, "Unknown SMI request.");
        bool ok = NvmlHelper.RunWorkerSmi(request.Executable, request.Arguments, request.Value, out string output);
        return new(ok) { Text = output };
    }

    private static GpuWorkerResponse HandleTelemetry(GpuWorkerRequest request, ref LhmMonitor monitor)
    {
        if (request.Operation == "lhm-release")
        {
            monitor?.Dispose();
            monitor = null;
            return new(true);
        }
        if (request.Operation != "lhm-read") return new(false, "Unknown telemetry request.");
        monitor ??= new LhmMonitor();
        monitor.Update();
        if (monitor.GpuNativeStale || monitor.ConsecutiveFailures >= LhmMonitor.FailureThreshold)
            throw new IOException("GPU telemetry session is no longer usable.");
        return new(true)
        {
            Telemetry = new(monitor.GpuPower, monitor.GpuTemperature, monitor.GpuClockMhz,
                monitor.AmdGpuMemoryClockMhz, monitor.GpuLoadPercent, monitor.GpuLoadSensorName,
                monitor.GpuHardwareSeen, monitor.GpuMemoryTotalMb, monitor.GpuMemoryUsedMb,
                monitor.GpuSharedMemoryTotalMb, monitor.GpuSharedMemoryUsedMb)
        };
    }

    private static GpuWorkerResponse HandleControl(GpuWorkerRequest request, ref NvidiaGpuControl nvidia)
    {
        switch (request.Operation)
        {
            case "vf-open":
                return new(NvapiVfCurve.OpenNative(out string openError), openError);
            case "vf-buffer":
                bool bufferOk = NvapiVfCurve.ExecuteNativeBuffer(request.FunctionId, request.Buffer, out byte[] data);
                return new(bufferOk) { Buffer = data };
            case "p0-read":
                bool read = NvapiPStates.TryGetP0Offsets(out int core, out int memory);
                return new(read, NvapiPStates.LastError) { Value = core, OtherValue = memory };
            case "p0-range":
                bool ranges = NvapiPStates.TryGetP0OffsetRange(out int cmin, out int cmax, out int mmin, out int mmax);
                return new(ranges, NvapiPStates.LastError) { Values = [cmin, cmax, mmin, mmax] };
            case "p0-set":
                bool set = NvapiPStates.TrySetP0Offsets(request.Value, request.OtherValue, out int actualCore, out int actualMemory);
                return new(set, NvapiPStates.LastError) { Value = actualCore, OtherValue = actualMemory };
            case "applications":
                bool applications = NvidiaGpuControl.TryGetActiveDgpuApplications(out var apps);
                return new(applications) { Applications = apps.Where(app => app.ProcessId != Environment.ProcessId).ToArray() };
        }
        if (request.Operation is not ("nvidia-info" or "nvidia-core" or "nvidia-memory"
            or "nvidia-temperature" or "nvidia-use" or "nvidia-clock-limit" or "nvidia-kill-apps"))
            return new(false, "Unknown control request.");
        nvidia ??= new NvidiaGpuControl();
        bool success;
        switch (request.Operation)
        {
            case "nvidia-info": success = nvidia.Refresh(); break;
            case "nvidia-core": success = nvidia.SetCoreOffset(request.Value); break;
            case "nvidia-memory": success = nvidia.SetMemoryOffset(request.Value); break;
            case "nvidia-temperature": return new(true) { Value = nvidia.ReadCurrentTemperature() ?? -1 };
            case "nvidia-use": return new(true) { Value = nvidia.GetGpuUse() ?? -1 };
            case "nvidia-clock-limit": return new(true) { Value = nvidia.GetMaxGPUCLock() };
            case "nvidia-kill-apps": nvidia.KillGPUApps(); return new(true);
            default: return new(false, "Unknown control request.");
        }
        return new(success) { Nvidia = new(nvidia.IsValid, nvidia.Name, nvidia.IsAvailable, nvidia.CoreOffset, nvidia.MemoryOffset) };
    }
}
