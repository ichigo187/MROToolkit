#nullable enable
using System;
using System.Collections.Generic;
using TopLapRgb.Core;

namespace MROToolkit.TopLapRGB;

// 附属灯光只有在明确接管后才允许写入，枚举和加载保存状态均不改变灯光。
internal class OptionalLightingDevice(ILightingDevice device) : ILightingDevice
{
    protected readonly object Gate = new();
    protected ILightingDevice Device => device;
    internal bool Controlled { get; private set; }
    public DeviceKey Key => device.Key;
    public string DriverId => device.DriverId;
    public DeviceCapabilities Capabilities => device.Capabilities;
    public IFirmwareController? Firmware => device.Firmware;
    public bool SoftwareStreaming { get { lock (Gate) return !Controlled || device.SoftwareStreaming; } }
    public bool Faulted => device.Faulted;
    public Func<string, bool>? InterfacePathFilter => device.InterfacePathFilter;

    internal virtual bool SetControl(bool controlled)
    {
        lock (Gate)
        {
            if (controlled && device.Faulted) return false;
            if (controlled == Controlled) return true;
            if (!controlled && !device.HandBackToFirmware()) return false;
            Controlled = controlled;
            return true;
        }
    }

    public bool BeginSoftwareStreaming()
    {
        lock (Gate) return !Controlled || device.BeginSoftwareStreaming();
    }
    public bool ReenterSoftwareStreaming()
    {
        lock (Gate) return !Controlled || device.ReenterSoftwareStreaming();
    }
    public void StopSoftwareStreaming()
    {
        lock (Gate)
        {
            if (Controlled) device.StopSoftwareStreaming();
        }
    }
    public bool HandBackToFirmware()
    {
        lock (Gate) return !Controlled || device.HandBackToFirmware();
    }
    public bool HandBackBestEffort()
    {
        lock (Gate) return !Controlled || device.HandBackBestEffort();
    }
    public bool SubmitFrame(ReadOnlySpan<LinearRgba> frame)
    {
        lock (Gate) return !Controlled || device.SubmitFrame(frame);
    }
    public bool SaveStaticFrame(ReadOnlySpan<LinearRgba> frame, bool persist)
    {
        lock (Gate) return Controlled && device.SaveStaticFrame(frame, persist);
    }
    public void ApplyKeyOverrides(IReadOnlyDictionary<string, int> overrides) => device.ApplyKeyOverrides(overrides);
    public void Dispose() { lock (Gate) device.Dispose(); }
}

internal sealed class OptionalNativeLightingDevice(ILightingDevice device) : OptionalLightingDevice(device), INativeEffectDevice
{
    private NativeEffectRequest? _pending;
    internal override bool SetControl(bool controlled)
    {
        lock (Gate)
        {
            if (controlled && Device.Faulted) return false;
            if (Controlled == controlled) return true;
            if (controlled && _pending is { } request
                && (!Device.BeginSoftwareStreaming() || !((INativeEffectDevice)Device).ApplyNativeEffect(request)))
            {
                Device.HandBackToFirmware();
                return false;
            }
            return base.SetControl(controlled);
        }
    }
    public bool ApplyNativeEffect(NativeEffectRequest request)
    {
        lock (Gate)
        {
            _pending = request;
            return !Controlled || ((INativeEffectDevice)Device).ApplyNativeEffect(request);
        }
    }
}
