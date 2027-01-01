using System;
using System.Threading.Tasks;
using MROToolkit.Desktop;

using MROToolkit.Desktop.Resources;
namespace MROToolkit.Desktop.Services;

/// <summary>
///  WPF 后端生命周期宿主：唯一负责 BackendProbe 的创建、连接超时、替换与释放。
/// <para>窗口只持有本宿主并订阅结果；不直接 new / Dispose BackendProbe。</para>
/// <para> 不重建上层 MechrevoHw/Service；连接成功后由 <see cref="WpfBackend"/> 统一发布。</para>
/// </summary>
internal sealed class BackendHost : IDisposable
{
    private readonly object _lifetimeGate = new();
    private bool _disposed;

    internal MROToolkit.Desktop.BackendProbe? Probe { get; private set; }

    internal string LastError { get; private set; } = "";

    internal bool TimedOut { get; private set; }

    internal bool Connected => Probe?.Connected == true;

    /// <summary>创建并连接一个新的 BackendProbe；超时/失败会自动释放本轮探针。</summary>
    internal async Task<bool> ConnectAsync(TimeSpan timeout)
    {
        BackendProbe probe;
        BackendProbe? previous;
        lock (_lifetimeGate)
        {
            if (_disposed)
            {
                LastError = WpfStrings.L("BackendHost 已释放", "BackendHost disposed");
                return false;
            }
            previous = Probe;
            Probe = probe = new BackendProbe();
            TimedOut = false;
            LastError = "";
        }
        previous?.Dispose();
        try
        {
            Task<bool> connect = probe.ConnectAsync();
            Task completed = await Task.WhenAny(connect, Task.Delay(timeout)).ConfigureAwait(false);
            lock (_lifetimeGate)
            {
                if (_disposed || !ReferenceEquals(Probe, probe)) return false;
            }
            if (completed != connect)
            {
                TimedOut = true;
                LastError = WpfStrings.L("连接超时（", "Connection timed out (") + (int)timeout.TotalSeconds + WpfStrings.L(" 秒）", " s)");
                if (TryAttach(probe, requireNucFallback: true))
                {
                    LastError = "";
                    return true;
                }
                DisposeProbe(probe);
                return false;
            }
            bool ok = await connect.ConfigureAwait(false);
            if (!ok)
            {
                if (TryAttach(probe, requireNucFallback: true))
                {
                    LastError = "";
                    return true;
                }
                LastError = probe.LastError;
                DisposeProbe(probe);
                return false;
            }
            LastError = "";
            return TryAttach(probe, requireNucFallback: false);
        }
        catch (Exception ex)
        {
            LastError = ex.GetType().Name + ": " + ex.Message;
            DisposeProbe(probe);
            return false;
        }
    }

    private bool TryAttach(BackendProbe probe, bool requireNucFallback)
    {
        lock (_lifetimeGate)
        {
            if (_disposed || !ReferenceEquals(Probe, probe)) return false;
            if (requireNucFallback && !probe.TryEnableNucUmiLocalReady()) return false;
            WpfBackend.Attach(probe.Hw, probe.Service);
            return true;
        }
    }

    private void DisposeProbe(BackendProbe expected)
    {
        lock (_lifetimeGate)
        {
            if (!ReferenceEquals(Probe, expected)) return;
            Probe = null;
        }
        try
        {
            expected.Dispose();
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        BackendProbe? probe;
        lock (_lifetimeGate)
        {
            if (_disposed) return;
            _disposed = true;
            probe = Probe;
            Probe = null;
        }
        try { probe?.Dispose(); }
        catch (Exception ex) { Logger.WriteLine("[shutdown] 后端清理失败：" + ex.GetType().Name); }
    }
}
