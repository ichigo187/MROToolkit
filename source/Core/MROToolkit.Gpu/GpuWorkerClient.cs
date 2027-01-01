using System;
using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace MROToolkit.Gpu;

/// <summary>显卡子进程的串行请求通道，失败请求不重发，后续请求按退避时间重建连接。</summary>
internal sealed class GpuWorkerClient : IDisposable
{
    private readonly object _gate = new();
    private readonly string _role;
    private readonly string _executable;
    private readonly int _timeoutMs;
    private readonly int _retryMs;
    private readonly CancellationTokenSource _shutdown = new();
    private int _disposeRequested;
    private Process _process;
    private WorkerProcessJob _job;
    private NamedPipeServerStream _pipe;
    private StreamReader _reader;
    private StreamWriter _writer;
    private string _session;
    private long _nextStart;
    private bool _disposed;
    private readonly RepeatedFailureLog _failureLog;

    internal GpuWorkerClient(string role, string executable = null, int timeoutMs = 5000, int retryMs = 3000)
    {
        _role = role;
        _failureLog = new RepeatedFailureLog("[gpu-worker] " + role);
        _executable = executable ?? Path.Combine(AppContext.BaseDirectory,
            role == "gpu-smi" ? "MROToolkit.GpuSmiQuery.exe" : "MROToolkit.GpuSensorControl.exe");
        _timeoutMs = timeoutMs;
        _retryMs = retryMs;
    }

    internal GpuWorkerResponse Execute(GpuWorkerRequest request)
    {
        lock (_gate)
        {
            if (_disposed || Volatile.Read(ref _disposeRequested) != 0) return new(false, "显卡接口已关闭");
            if (Environment.TickCount64 < _nextStart) return new(false, "显卡接口暂不可用，请稍后重试");
            try
            {
                EnsureConnected();
                if (request.ExpectedSession != null && request.ExpectedSession != _session)
                    return new(false, "显卡接口已重建，请重新读取后应用");
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
                deadline.CancelAfter(_timeoutMs);
                _writer.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(), deadline.Token).GetAwaiter().GetResult();
                _writer.FlushAsync(deadline.Token).GetAwaiter().GetResult();
                string line = _reader.ReadLineAsync(deadline.Token).AsTask().GetAwaiter().GetResult();
                var response = line == null ? null : JsonSerializer.Deserialize<GpuWorkerResponse>(line);
                if (response == null || response.Session != _session) throw new IOException("Invalid GPU worker response.");
                string recovered = _failureLog.Recover(Environment.TickCount64);
                if (recovered != null) Logger.WriteInfo(recovered);
                return response;
            }
            catch (Exception ex)
            {
                // 超时的写入可能已经执行，返回失败并终止会话，不能自动重放。
                StopProcess();
                _nextStart = Environment.TickCount64 + _retryMs;
                if (_shutdown.IsCancellationRequested) return new(false, "显卡接口已关闭");
                string code = ex is Win32Exception native ? "Win32=" + native.NativeErrorCode : "HRESULT=0x" + ex.HResult.ToString("X8");
                string detail = $"操作={request.Operation} · {ex.GetType().Name} · {code} · {ex.Message} · 路径={_executable}";
                string failure = _failureLog.Record(detail, Environment.TickCount64);
                if (failure != null) Logger.WriteError(failure);
                else if (request.Operation is not ("lhm-read" or "lhm-release" or "smi" or "ping"))
                    Logger.WriteError("[gpu-worker] 手动请求失败 · " + detail);
                return new(false, "显卡接口无响应或已退出，请重新读取后重试");
            }
        }
    }

    private void EnsureConnected()
    {
        if (_process is { HasExited: false } && _pipe is { IsConnected: true }) return;
        StopProcess();
        string pipeName = "MROToolkit.Gpu." + Guid.NewGuid().ToString("N");
        _pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        _session = Guid.NewGuid().ToString("N");
        var start = new ProcessStartInfo(_executable)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppContext.BaseDirectory
        };
        start.Environment["DOTNET_gcServer"] = "0";
        start.Environment["DOTNET_GCConserveMemory"] = "5";
        start.Environment[Logger.LogDirectoryOverrideVariable] = Path.Combine(Logger.appPath, "gpu-workers", _role);
        start.ArgumentList.Add("--" + _role);
        start.ArgumentList.Add(pipeName);
        start.ArgumentList.Add(_session);
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _job = new WorkerProcessJob();
        _process = Process.Start(start) ?? throw new IOException("GPU worker did not start.");
        _job.Assign(_process);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        deadline.CancelAfter(_timeoutMs);
        _pipe.WaitForConnectionAsync(deadline.Token).GetAwaiter().GetResult();
        _reader = new StreamReader(_pipe, new UTF8Encoding(false), false, 4096, true);
        _writer = new StreamWriter(_pipe, new UTF8Encoding(false), 4096, true);
        string ready = _reader.ReadLineAsync(deadline.Token).AsTask().GetAwaiter().GetResult();
        if (ready != "MRT_GPU_1 " + _session) throw new IOException("GPU worker handshake failed.");
    }

    private void StopProcess()
    {
        // 先杀进程树再关闭管道，避免同步清理卡在未完成的驱动请求上。
        try { if (_process is { HasExited: false }) _process.Kill(entireProcessTree: true); } catch { }
        _job?.Dispose();
        _job = null;
        try { _pipe?.Dispose(); } catch { }
        try { _reader?.Dispose(); } catch { }
        try { _writer?.Dispose(); } catch { }
        _pipe = null;
        _reader = null;
        _writer = null;
        _process?.Dispose();
        _process = null;
        _session = null;
    }

    public void Dispose()
    {
        // 先取消连接和请求，再等待串行闸门，退出不必等到驱动请求超时。
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0) return;
        _shutdown.Cancel();
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            StopProcess();
            _shutdown.Dispose();
        }
    }
}

public static class GpuWorkerServices
{
    internal static readonly GpuWorkerClient Smi = new("gpu-smi");
    internal static readonly GpuWorkerClient Native = new("gpu-native", timeoutMs: 10000);

    public static void Shutdown()
    {
        Smi.Dispose();
        Native.Dispose();
    }
}
