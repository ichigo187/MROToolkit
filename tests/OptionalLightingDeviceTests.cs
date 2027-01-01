#nullable enable
using System;
using TopLapRgb.Core;
using MROToolkit.TopLapRGB;
using Xunit;

namespace MROToolkit.Tests;

public class OptionalLightingDeviceTests
{
    private sealed class Device : ILightingDevice, INativeEffectDevice
    {
        public DeviceKey Key => new("aux-test");
        public string DriverId => "test-aux";
        public bool SoftwareStreaming { get; private set; }
        public bool Faulted => false;
        public int Writes;
        public int Starts;
        public int Handbacks;
        public bool RejectWrite;
        public bool RejectHandback;
        public NativeEffectRequest? LastRequest;
        public bool BeginSoftwareStreaming() { Starts++; SoftwareStreaming = true; return true; }
        public bool ReenterSoftwareStreaming() => BeginSoftwareStreaming();
        public void StopSoftwareStreaming() => SoftwareStreaming = false;
        public bool HandBackToFirmware()
        {
            Handbacks++;
            if (RejectHandback) return false;
            SoftwareStreaming = false;
            return true;
        }
        public bool SubmitFrame(ReadOnlySpan<LinearRgba> frame) { Writes++; return !RejectWrite; }
        public bool ApplyNativeEffect(NativeEffectRequest request) { Writes++; LastRequest = request; return !RejectWrite; }
        public void Dispose() { }
    }

    [Fact]
    public void DiscoveryAndSavedStateRemainSilentUntilTakeover()
    {
        var device = new Device();
        using var optional = new OptionalNativeLightingDevice(device);
        Assert.True(optional.BeginSoftwareStreaming());
        Assert.True(optional.ApplyNativeEffect(new("breathing", "#ff0000", 0.5f, 1, true)));
        Assert.True(optional.HandBackToFirmware());
        Assert.Equal(0, device.Starts);
        Assert.Equal(0, device.Writes);
        Assert.Equal(0, device.Handbacks);
        Assert.True(optional.SetControl(true));
        Assert.Equal(1, device.Starts);
        Assert.Equal(1, device.Writes);
        Assert.Equal("breathing", device.LastRequest!.Effect);
        Assert.True(optional.SetControl(false));
        Assert.True(optional.ApplyNativeEffect(NativeEffectRequest.Off));
        Assert.Equal(1, device.Writes);
    }

    [Fact]
    public void FailedTakeoverHandsBackAndPreservesBuiltInOwnership()
    {
        var device = new Device { RejectWrite = true };
        using var optional = new OptionalNativeLightingDevice(device);
        optional.ApplyNativeEffect(new("static", "#ffffff", 0.5f, 1, true));
        Assert.False(optional.SetControl(true));
        Assert.False(optional.Controlled);
        Assert.False(device.SoftwareStreaming);
        Assert.Equal(1, device.Handbacks);
    }

    [Fact]
    public void FailedHandbackKeepsRuntimeOwnership()
    {
        var device = new Device();
        using var optional = new OptionalNativeLightingDevice(device);
        Assert.True(optional.SetControl(true));
        device.RejectHandback = true;
        Assert.False(optional.SetControl(false));
        Assert.True(optional.Controlled);
    }

    [Fact]
    public void FrameDevicesWriteOnlyWhileControlled()
    {
        var device = new Device();
        using var optional = new OptionalLightingDevice(device);
        Assert.True(optional.SubmitFrame(new LinearRgba[3]));
        Assert.Equal(0, device.Writes);
        Assert.True(optional.SetControl(true));
        Assert.True(optional.BeginSoftwareStreaming());
        Assert.True(optional.SubmitFrame(new LinearRgba[3]));
        Assert.Equal(1, device.Writes);
        Assert.True(optional.SetControl(false));
        optional.SubmitFrame(new LinearRgba[3]);
        Assert.Equal(1, device.Writes);
    }
}
