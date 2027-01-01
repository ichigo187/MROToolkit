#nullable enable
using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MROToolkit.Contracts;
using Xunit;

namespace MROToolkit.Tests;

public class TopLapBackendTests
{
    [Fact]
    public async Task QuickSettingsPersistWithoutLegacyBatteryPolicyOverwritingThem()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TopLapRGB");
        string assemblyPath = Path.Combine(directory, "MROToolkit.TopLapRGB.dll");
        string statePath = Path.Combine(Path.GetTempPath(), "mrt-tlr-quick-" + Guid.NewGuid(), "state.json");
        var context = new Context(assemblyPath);
        ILightingBackend Create() => (ILightingBackend)Activator.CreateInstance(context.LoadFromAssemblyPath(assemblyPath)
            .GetType("MROToolkit.TopLapRGB.LightingBackend", true)!)!;
        var options = new LightingBackendOptions(directory, statePath, "", false, true, _ => { }, OffOnBattery: true);
        try
        {
            await using (var backend = Create())
            {
                backend.Start(options);
                Assert.True(backend.UpdateGlobalState("""
                    {"MasterBrightness":72,"IdleTimeoutSeconds":120,"IdleAction":"off",
                     "IdleFadeSeconds":13,"WakeFadeSeconds":9,"DcPolicy":"Normal"}
                    """));
                Assert.True(backend.UpdateGlobalState("""{"GlobalSpeedScale":0.85}"""));
                var state = JsonNode.Parse(backend.GetGlobalState())!;
                Assert.Equal(120, state["IdleTimeoutSeconds"]!.GetValue<int>());
                Assert.Equal(72, state["MasterBrightness"]!.GetValue<int>());
            }
            Assert.True(File.Exists(statePath));
            await using (var backend = Create())
            {
                backend.Start(options);
                var state = JsonNode.Parse(backend.GetGlobalState())!;
                Assert.Equal("Normal", state["DcPolicy"]!.GetValue<string>());
                Assert.Equal("off", state["IdleAction"]!.GetValue<string>());
                Assert.Equal(120, state["IdleTimeoutSeconds"]!.GetValue<int>());
                Assert.Equal(13, state["IdleFadeSeconds"]!.GetValue<int>());
                Assert.Equal(9, state["WakeFadeSeconds"]!.GetValue<int>());
                Assert.Equal(0.85, state["GlobalSpeedScale"]!.GetValue<double>());
                Assert.True(backend.UpdateGlobalState("""{"DcPolicy":"Off"}"""));
                Assert.Equal("Off", JsonNode.Parse(backend.GetGlobalState())!["DcPolicy"]!.GetValue<string>());
                Assert.True(backend.UpdateGlobalState("""{"DcPolicy":"PowerSave"}"""));
                Assert.Equal("PowerSave", JsonNode.Parse(backend.GetGlobalState())!["DcPolicy"]!.GetValue<string>());
            }
        }
        finally { context.Unload(); }
    }

    [Theory]
    [InlineData("rk-r98-ansi", 99)]
    [InlineData("langtu-t98", 102)]
    [InlineData("tongfang-ansi-101", 101)]
    [InlineData("tongfang-gm5-ansi-85", 85)]
    public void KeyboardPreviewCoordinatesPreserveLayoutBounds(string layoutId, int keyCount)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TopLapRGB");
        string path = Path.Combine(directory, "MROToolkit.TopLapRGB.dll");
        var context = new Context(path);
        try
        {
            Type backendType = context.LoadFromAssemblyPath(path).GetType("MROToolkit.TopLapRGB.LightingBackend", true)!;
            Type layoutType = context.LoadFromAssemblyName(new AssemblyName("TopLapRgb.Core"))
                .GetType("TopLapRgb.Core.KeyboardLayout", true)!;
            object layout = layoutType.GetMethod("LoadFile")!.Invoke(null, [Path.Combine(directory, "layouts", layoutId + ".json")])!;
            string json = (string)backendType.GetMethod("SerializeLayout", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [layout])!;
            var document = JsonNode.Parse(json)!;
            double width = document["Width"]!.GetValue<double>();
            double height = document["Height"]!.GetValue<double>();
            var leds = document["Leds"]!.AsArray();
            Assert.Equal(keyCount, leds.Count);
            foreach (var led in leds)
            {
                double x = led!["X"]!.GetValue<double>();
                double y = led["Y"]!.GetValue<double>();
                double w = led["Width"]!.GetValue<double>();
                double h = led["Height"]!.GetValue<double>();
                Assert.InRange(x, -0.001, width);
                Assert.InRange(y, -0.001, height);
                Assert.InRange(x + w, 0, width + 0.001);
                Assert.InRange(y + h, 0, height + 0.001);
                Assert.True(w > 0 && h > 0);
            }
            object roundTrip = layoutType.GetMethod("FromJson")!.Invoke(null, [json])!;
            Assert.Equal(layoutType.GetProperty("Width")!.GetValue(layout), layoutType.GetProperty("Width")!.GetValue(roundTrip));
        }
        finally { context.Unload(); }
    }

    private sealed class Context(string path) : AssemblyLoadContext(isCollectible: true)
    {
        private readonly AssemblyDependencyResolver _resolver = new(path);
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == typeof(ILightingBackend).Assembly.GetName().Name) return typeof(ILightingBackend).Assembly;
            string? resolved = _resolver.ResolveAssemblyToPath(name);
            return resolved == null ? null : LoadFromAssemblyPath(resolved);
        }
    }

    [Fact]
    public async Task IsolatedComponentsRenderPersistReloadAndStopWithoutHardware()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TopLapRGB");
        string assemblyPath = Path.Combine(directory, "MROToolkit.TopLapRGB.dll");
        Assert.True(File.Exists(assemblyPath));
        Assert.True(File.Exists(Path.Combine(directory, "layouts", "templates", "laptop-ansi-101.json")));
        string statePath = Path.Combine(Path.GetTempPath(), "mrt-tlr-" + Guid.NewGuid(), "state.json");
        var context = new Context(assemblyPath);
        ILightingBackend Create() => (ILightingBackend)Activator.CreateInstance(context.LoadFromAssemblyPath(assemblyPath)
            .GetType("MROToolkit.TopLapRGB.LightingBackend", true)!)!;
        var options = new LightingBackendOptions(directory, statePath, "", false, true, _ => { });
        try
        {
            await using (var backend = Create())
            {
                backend.Start(options);
                backend.SetPreviewVisible(true);
                var device = Assert.Single(backend.GetDevices());
                Assert.False(device.Attached);
                Assert.False(File.Exists(statePath));
                var state = JsonNode.Parse(device.StateJson)!.AsObject();
                state["Enabled"] = true;
                state["ControlSource"] = "Software";
                state["Brightness"] = 1;
                state["Layers"] = JsonNode.Parse("""
                    [{"Id":"test","Effect":"static-solid","Visible":true,"Blend":"Normal","Opacity":1,"Params":{"color":"#ff0000"}}]
                    """);
                Assert.True(backend.ApplyDevice(device.Key, state.ToJsonString()));
                byte[]? frame = null;
                for (int attempt = 0; attempt < 80; attempt++)
                {
                    frame = backend.GetFrame(device.Key);
                    if (frame is { Length: > 0 } && frame[0] > 200) break;
                    await Task.Delay(25);
                }
                Assert.NotNull(frame);
                Assert.True(frame.Length > 0);
                Assert.True(frame[0] > 200);
                Assert.Equal(0, frame[1]);
                Assert.Equal(0, frame[2]);
                backend.Suspend();
                backend.Resume();
            }
            Assert.True(File.Exists(statePath));
            await using (var reloaded = Create())
            {
                reloaded.Start(options);
                var device = Assert.Single(reloaded.GetDevices());
                var state = JsonNode.Parse(device.StateJson)!;
                Assert.True(state["Enabled"]!.GetValue<bool>());
                Assert.Equal("static-solid", state["Layers"]![0]!["Effect"]!.GetValue<string>());
            }
        }
        finally { context.Unload(); }
    }
}
