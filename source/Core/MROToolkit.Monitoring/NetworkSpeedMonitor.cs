using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace MROToolkit.Monitoring;

public sealed record NetworkSpeedSnapshot(double? Download, double? Upload, string Adapter);

/// <summary>按需读取当前网络出口的累计字节，以实际采样间隔计算速率。</summary>
public sealed class NetworkSpeedMonitor
{
    private readonly object _gate = new();
    private readonly NetworkSpeedStatistics _statistics = new();
    private NetworkSpeedSnapshot _snapshot = new(null, null, "");
    private bool _sampling;
    private long _nextSample;
    private int _generation;

    public NetworkSpeedSnapshot Read()
    {
        lock (_gate)
        {
            if (!_sampling && Environment.TickCount64 >= _nextSample)
            {
                _sampling = true;
                int generation = _generation;
                _ = Task.Run(() => Sample(generation));
            }
            return _snapshot;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _generation++;
            _statistics.Reset();
            _snapshot = new(null, null, "");
            _nextSample = 0;
        }
    }

    private void Sample(int generation)
    {
        string id = "", name = "";
        long received = 0, sent = 0;
        try
        {
            var adapters = NetworkInterface.GetAllNetworkInterfaces().Where(adapter =>
                adapter.OperationalStatus == OperationalStatus.Up &&
                adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211).ToArray();
            // 跟随路由出口，避免物理网卡与虚拟网卡的流量重复累计。
            uint route = GetBestInterface(0x01010101, out uint index) == 0 ? index : 0;
            var adapter = adapters.FirstOrDefault(item => route != 0 && item.Supports(NetworkInterfaceComponent.IPv4) && item.GetIPProperties().GetIPv4Properties()?.Index == route)
                ?? adapters.Where(item => item.GetIPProperties().GatewayAddresses.Count > 0).OrderBy(item => item.Id, StringComparer.Ordinal).FirstOrDefault();
            if (adapter != null)
            {
                var counters = adapter.GetIPStatistics();
                id = adapter.Id;
                name = adapter.Name;
                received = counters.BytesReceived;
                sent = counters.BytesSent;
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or InvalidOperationException or NotSupportedException) { }
        finally
        {
            lock (_gate)
            {
                _sampling = false;
                if (generation == _generation)
                {
                    _snapshot = _statistics.Update(id, name, received, sent, Environment.TickCount64);
                    _nextSample = Environment.TickCount64 + 1000;
                }
            }
        }
    }

    [DllImport("iphlpapi.dll")]
    private static extern uint GetBestInterface(uint destination, out uint index);
}

internal sealed class NetworkSpeedStatistics
{
    private string _adapter = "";
    private long _received, _sent, _time;

    internal void Reset() => _adapter = "";

    internal NetworkSpeedSnapshot Update(string adapter, string name, long received, long sent, long now)
    {
        double? download = null, upload = null;
        long elapsed = now - _time;
        if (adapter.Length > 0 && adapter == _adapter && elapsed > 0 && elapsed <= 30000
            && received >= _received && sent >= _sent)
        {
            download = (received - _received) * 1000d / elapsed;
            upload = (sent - _sent) * 1000d / elapsed;
        }
        _adapter = adapter;
        _received = received;
        _sent = sent;
        _time = now;
        return new(download, upload, name);
    }
}
