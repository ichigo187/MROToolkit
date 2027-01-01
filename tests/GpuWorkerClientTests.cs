using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using MROToolkit.Gpu;
using Xunit;

namespace MROToolkit.Tests;

public sealed class GpuWorkerClientTests
{
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "GpuWorkerTestHost", "GpuWorkerTestHost.exe");

    [Theory]
    [InlineData("gpu-native", "smi")]
    [InlineData("gpu-smi", "vf-open")]
    public void ProductionHostStartsAndRejectsOtherRoleWithoutOpeningHardware(string role, string wrongOperation)
    {
        using var client = new GpuWorkerClient(role);
        GpuWorkerResponse initial = client.Execute(new("ping"));
        Assert.True(initial.Success, initial.Error);
        using var process = Process.GetProcessById(initial.Value);
        Assert.Equal(role == "gpu-smi" ? "MROToolkit.GpuSmiQuery" : "MROToolkit.GpuSensorControl", process.ProcessName);
        Assert.False(client.Execute(new(wrongOperation)).Success);
        GpuWorkerResponse next = client.Execute(new("ping"));
        Assert.True(next.Success, next.Error);
        Assert.Equal(initial.Session, next.Session);
    }

    [Fact]
    public void RoundTripUsesOneSessionAndSerializesConcurrentRequests()
    {
        using var client = new GpuWorkerClient("gpu-native", Fixture);
        GpuWorkerResponse first = client.Execute(new("ping"));
        Assert.True(first.Success, first.Error);
        Parallel.For(0, 16, index =>
        {
            GpuWorkerResponse reply = client.Execute(new("echo") { Value = index, Buffer = [1, 2, 3] });
            Assert.True(reply.Success, reply.Error);
            Assert.Equal(first.Session, reply.Session);
            Assert.Equal(index, reply.OtherValue);
            Assert.Equal(new byte[] { 1, 2, 3 }, reply.Buffer);
        });
    }

    [Fact]
    public void CrashFailsCurrentRequestAndNextRequestStartsNewSession()
    {
        using var client = new GpuWorkerClient("gpu-native", Fixture, retryMs: 0);
        GpuWorkerResponse initial = client.Execute(new("ping"));
        Assert.True(initial.Success, initial.Error);
        Assert.False(client.Execute(new("crash")).Success);
        GpuWorkerResponse recovered = client.Execute(new("ping"));
        Assert.True(recovered.Success, recovered.Error);
        Assert.NotEqual(initial.Session, recovered.Session);
        Assert.NotEqual(initial.Value, recovered.Value);
        Assert.False(client.Execute(new("write") { ExpectedSession = initial.Session }).Success);
    }

    [Fact]
    public void HungRequestTimesOutAndDisposalStopsFurtherStarts()
    {
        var client = new GpuWorkerClient("gpu-smi", Fixture, timeoutMs: 1500, retryMs: 0);
        GpuWorkerResponse initial = client.Execute(new("ping"));
        Assert.True(initial.Success, initial.Error);
        var watch = Stopwatch.StartNew();
        Assert.False(client.Execute(new("hang")).Success);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8));
        Assert.True(HasExited(initial.Value));
        Assert.True(client.Execute(new("ping")).Success);
        client.Dispose();
        Assert.False(client.Execute(new("ping")).Success);
    }

    [Fact]
    public async Task DisposalCancelsHungRequestBeforeItsNormalTimeout()
    {
        using var client = new GpuWorkerClient("gpu-native", Fixture, timeoutMs: 30000, retryMs: 0);
        var initial = client.Execute(new("ping"));
        Assert.True(initial.Success, initial.Error);
        Task<GpuWorkerResponse> request = Task.Run(() => client.Execute(new("hang")));
        await Task.Delay(200);
        var watch = Stopwatch.StartNew();
        await Task.Run(client.Dispose).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False((await request.WaitAsync(TimeSpan.FromSeconds(5))).Success);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        Assert.True(HasExited(initial.Value));
        Assert.False(client.Execute(new("ping")).Success);
    }

    [Fact]
    public void ChannelsUseSeparateProcessesAndDisposalKillsChildren()
    {
        using var telemetry = new GpuWorkerClient("gpu-smi", Fixture);
        var control = new GpuWorkerClient("gpu-native", Fixture);
        GpuWorkerResponse telemetryPid = telemetry.Execute(new("ping"));
        GpuWorkerResponse controlPid = control.Execute(new("ping"));
        Assert.True(telemetryPid.Success && controlPid.Success);
        Assert.NotEqual(telemetryPid.Value, controlPid.Value);
        GpuWorkerResponse child = control.Execute(new("child"));
        Assert.True(child.Success);
        control.Dispose();
        Assert.True(HasExited(controlPid.Value));
        Assert.True(HasExited(child.Value));
        Assert.True(telemetry.Execute(new("ping")).Success);
    }

    [Fact]
    public void MissingWorkerFailsWithoutFallingBackToNativeCalls()
    {
        using var client = new GpuWorkerClient("gpu-native", Path.Combine(AppContext.BaseDirectory, "missing.exe"));
        Assert.False(client.Execute(new("ping")).Success);
    }

    private static bool HasExited(int processId)
    {
        try { using var process = Process.GetProcessById(processId); return process.WaitForExit(3000); }
        catch (ArgumentException) { return true; }
    }
}
