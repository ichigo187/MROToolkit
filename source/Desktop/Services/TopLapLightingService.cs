using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using MROToolkit.Contracts;
using MROToolkit.Hardware;

namespace MROToolkit.Desktop.Services;

internal static class TopLapLightingService
{
    private sealed class BackendContext(string path) : AssemblyLoadContext("MRT.TopLapRGB", isCollectible: true)
    {
        private readonly AssemblyDependencyResolver _resolver = new(path);
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == typeof(ILightingBackend).Assembly.GetName().Name) return typeof(ILightingBackend).Assembly;
            string? resolved = _resolver.ResolveAssemblyToPath(name);
            return resolved == null ? null : LoadFromAssemblyPath(resolved);
        }
        protected override nint LoadUnmanagedDll(string name)
        {
            string? resolved = _resolver.ResolveUnmanagedDllToPath(name);
            return resolved == null ? 0 : LoadUnmanagedDllFromPath(resolved);
        }
    }

    private static readonly SemaphoreSlim Lifecycle = new(1, 1);
    private static BackendContext? _context;
    private static ILightingBackend? _backend;
    private static volatile bool _stopping;
    private static readonly HashSet<object> PreviewConsumers = [];
    internal static event Action<string, string>? DeviceStateApplied;
    internal static bool OwnsKeyboard => ExternalLightingControl.Active;
    internal static bool Enabled => SupportsBuiltInKeyboard || AppConfig.Is("tlr_lighting_enabled");
    internal static ILightingBackend? Backend => _backend;
    internal static event Action? DeviceControlChanged;
    internal static LightingBackendDevice? FindChannel(string topic) =>
        _backend?.GetDevices().FirstOrDefault(device => device.Topic == topic && device.Attached);

    internal static void RefreshChannelOwnership()
    {
        var devices = _backend?.GetDevices() ?? [];
        foreach (string topic in new[] { LightingTopics.Lightbar, LightingTopics.Logo, LightingTopics.Hinge, LightingTopics.Sync })
            ExternalLightingControl.SetChannel(topic, devices.Any(device => device.Topic == topic && device.Controlled));
    }

    internal static async Task<bool> SetDeviceControlAsync(string key, bool controlled)
    {
        if (_stopping) return false;
        var backend = _backend;
        var device = backend?.GetDevices().FirstOrDefault(item => item.Key == key && item.Attached);
        if (backend == null || device == null || device.Topic == LightingTopics.Keyboard) return false;
        if (controlled && !device.Controlled && LightingSettingsStore.TryLoad(device.Topic, out var saved))
            backend.ApplyDevice(key, BuildChannelState(device, new(device.Topic, saved.Effect, saved.PowerOn,
                saved.Light, saved.Speed, saved.ColorArgb)));
        if (controlled) ExternalLightingControl.SetChannel(device.Topic, true);
        bool success;
        try { success = await Task.Run(() => backend.SetDeviceControl(key, controlled)); }
        catch
        {
            ExternalLightingControl.SetChannel(device.Topic, device.Controlled);
            throw;
        }
        if (_stopping) return false;
        if (!success)
        {
            ExternalLightingControl.SetChannel(device.Topic, device.Controlled);
            return false;
        }
        ExternalLightingControl.SetChannel(device.Topic, controlled);
        if (!Program.UiAuditMode && !Program.LightingUiPreviewMode)
        {
            AppConfig.Set("tlr_controlled_lights", string.Join('|', backend.GetDevices()
                .Where(item => item.Controlled && item.Topic != LightingTopics.Keyboard).Select(item => item.Key).Order()));
            AppConfig.Set("tlr_lighting_enabled", 1);
            AppConfig.Flush();
        }
        DeviceControlChanged?.Invoke();
        return true;
    }

    private static bool ApplyChannel(ExternalLightRequest request)
    {
        var device = FindChannel(request.Topic);
        return device is { Controlled: true }
            && ApplyDevice(device.Key, BuildChannelState(device, request));
    }

    private static string BuildChannelState(LightingBackendDevice device, ExternalLightRequest request)
    {
        var state = JsonNode.Parse(device.StateJson)!.AsObject();
        if (request.Power.HasValue) state["Enabled"] = request.Power.Value;
        if (request.Brightness.HasValue) state["Brightness"] = Math.Clamp(request.Brightness.Value / 4.0, 0, 1);
        var layers = state["Layers"] as JsonArray ?? [];
        if (layers.Count == 0) layers.Add(new JsonObject { ["Effect"] = "static-solid", ["Visible"] = true });
        var layer = layers[0]!.AsObject();
        if (request.Effect != null) layer["Effect"] = request.Effect switch
        {
            "Single" => "static-solid", "Breathing" => "breathing", "Wave" => "wave",
            "Rainbow" or "ColorMarquee" or "Mix" => "color-cycle", "Impact" or "Raindrop" => "rain",
            _ => "static-solid"
        };
        string selected = layer["Effect"]?.GetValue<string>() ?? "static-solid";
        var effects = JsonNode.Parse(device.CapabilitiesJson)?["NativeEffects"] as JsonObject;
        if (effects is { Count: > 0 } && !effects.ContainsKey(selected == "static-solid" ? "static" : selected))
            layer["Effect"] = "static-solid";
        var parameters = layer["Params"] as JsonObject ?? [];
        if (request.ColorArgb.HasValue) parameters["color"] = $"#{request.ColorArgb.Value & 0xFFFFFF:X6}";
        parameters["colorMode"] = "single";
        if (request.Speed.HasValue) parameters["speed"] = Math.Clamp(request.Speed.Value / 4.0, 0, 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (layer["Params"] == null) layer["Params"] = parameters;
        if (state["Layers"] == null) state["Layers"] = layers;
        return state.ToJsonString();
    }
    internal static int LegacyKeyboardBrightness
    {
        get
        {
            var keyboard = _backend?.GetDevices().FirstOrDefault(item => item.DriverId == "tongfang-hid-keyboard");
            return keyboard == null ? WpfBackend.rgb?.Brightness ?? 100
                : (int)Math.Round((JsonNode.Parse(keyboard.StateJson)?["Brightness"]?.GetValue<double>() ?? 1) * 100);
        }
    }
    internal static string ComponentDirectory => Path.Combine(AppContext.BaseDirectory, "TopLapRGB");
    private static string StatePath => Program.UiAuditMode || Program.LightingUiPreviewMode
        ? Path.Combine(Path.GetTempPath(), "MROToolkitLightingPreview", "lighting.json")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MROToolkit", "TopLapRGB", "lighting.json");

    private static string? ReadInitialKeyboardState()
    {
        if (!LightingSettingsStore.TryLoad(LightingTopics.Keyboard, out var saved))
        {
            var rgb = WpfBackend.rgb;
            if (rgb == null) return null;
            var color = rgb.KbHidMode == 0 ? rgb.BreathColor
                : rgb.KbHidMode == 9 && rgb.StaticColors.Length > 0 ? rgb.StaticColors[0] : rgb.EffectColor;
            saved = new("hid:" + rgb.KbHidMode, KeyboardRgb.MapSoftwareBrightnessToHardwareLevel(rgb.Brightness),
                1, color.ToArgb(), rgb.KbPowerOn, BrightnessPct: rgb.Brightness);
        }
        string effect = saved.Effect switch
        {
            "Breathing" => "breathing", "Rainbow" or "Manual" => "rainbow",
            "Wave" => "wave", _ => "static-solid"
        };
        if (saved.Effect?.StartsWith("hid:", StringComparison.OrdinalIgnoreCase) == true
            && int.TryParse(saved.Effect.AsSpan(4), out int mode))
            effect = mode switch
            {
                0 => "breathing", 1 or 18 => "wave", 2 or 23 => "sparkle", 3 => "reactive-key",
                4 => "vortex", 5 => "lightning", 6 => "fire", 7 or 8 => "rain", 10 or 19 => "ripple",
                11 => "audio-viz", 20 => "marquee", 21 => "flow", _ => "static-solid"
            };
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            Enabled = saved.PowerOn, ControlSource = "Software",
            Brightness = Math.Clamp((saved.BrightnessPct >= 0 ? saved.BrightnessPct : saved.Light * 25) / 100.0, 0, 1),
            Layers = new[] { new { Id = "mrt-keyboard", Effect = effect, Visible = true, Blend = "Normal", Opacity = 1,
                Params = new Dictionary<string, string> { ["color"] = $"#{saved.ColorArgb & 0xFFFFFF:X6}", ["colorMode"] = "single" } } }
        });
    }

    internal static bool SupportsBuiltInKeyboard
    {
        get
        {
            bool tongfang = WpfBackend.IsTongfangFamily;
            bool nuc = WpfBackend.MachineIsNucUmiFamily;
            string board = BoardWhitelist.ReadBoardProduct();
            return MatchesDefaultKeyboardRoute(tongfang, nuc, true, board)
                && KeyboardChannelPolicy.IsTopLapKeyboard(WpfBackend.HwOrProgram);
        }
    }

    internal static bool MatchesDefaultKeyboardRoute(bool tongfang, bool nucUmi, bool hid, string? board) =>
        hid && (nucUmi ? string.Equals(board?.Trim(), "LAPKC71F", StringComparison.OrdinalIgnoreCase) : tongfang);

    internal static async Task<ILightingBackend> StartAsync(bool includeBuiltInKeyboard = true)
    {
        await Lifecycle.WaitAsync().ConfigureAwait(false);
        bool suspendedLegacy = false;
        try
        {
            if (_stopping) throw new InvalidOperationException("灯光运行时正在退出");
            bool preview = Program.UiAuditMode || Program.LightingUiPreviewMode;
            bool keyboard = !preview && includeBuiltInKeyboard && SupportsBuiltInKeyboard;
            if (_backend != null)
            {
                if (keyboard == OwnsKeyboard) return _backend;
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                _backend.DevicesChanged -= RefreshChannelOwnership;
                await _backend.DisposeAsync().ConfigureAwait(false);
                _backend = null;
                ExternalLightingControl.SetActive(false);
                ExternalLightingControl.ClearChannels();
                _context?.Unload();
                _context = null;
            }
            if (keyboard)
            {
                ExternalLightingControl.SetActive(true);
                if (WpfBackend.rgb is { } rgb && !await Task.Run(rgb.SuspendForExternalLighting).ConfigureAwait(false))
                    throw new IOException("键盘灯帧流尚未停止");
                suspendedLegacy = true;
            }
            Logger.WriteLine($"[tlr] mode={(preview ? "preview" : "hardware")} builtInKeyboard={keyboard}");
            string assemblyPath = Path.Combine(ComponentDirectory, "MROToolkit.TopLapRGB.dll");
            _context = new BackendContext(assemblyPath);
            var assembly = _context.LoadFromAssemblyPath(assemblyPath);
            _backend = (ILightingBackend)Activator.CreateInstance(assembly.GetType("MROToolkit.TopLapRGB.LightingBackend", true)!)!;
            var options = new LightingBackendOptions(ComponentDirectory, StatePath, preview ? "" : BoardWhitelist.ReadBoardProduct(),
                keyboard, preview, message => Logger.WriteLine(message), AppConfig.Is("lighting_off_on_battery"),
                !preview && WpfBackend.IsTongfangFamily && !WpfBackend.MachineIsNucUmiFamily,
                (AppConfig.GetString("tlr_controlled_lights") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries),
                ReadInitialKeyboardState());
            if (options.AllowTongfangAuxiliary)
            {
                foreach (string key in options.ControlledDevices ?? [])
                {
                    string? topic = key.Split(':').Last() switch
                    {
                        "lightbar" => LightingTopics.Lightbar, "logo" => LightingTopics.Logo,
                        "hinge" => LightingTopics.Hinge, _ => null
                    };
                    if (topic != null) ExternalLightingControl.SetChannel(topic, true);
                }
            }
            await Task.Run(() => _backend.Start(options)).ConfigureAwait(false);
            _backend.DevicesChanged += RefreshChannelOwnership;
            SyncPolicy();
            _ = _backend.GetDevices();
            ExternalLightingControl.ApplyState = SetKeyboardState;
            ExternalLightingControl.ApplyChannel = ApplyChannel;
            RefreshChannelOwnership();
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            return _backend;
        }
        catch
        {
            if (_backend != null)
            {
                try { await _backend.DisposeAsync().ConfigureAwait(false); }
                catch (Exception ex) { Logger.WriteError("[tlr] 启动清理失败 " + ex.Message); }
            }
            _backend = null;
            ExternalLightingControl.ClearChannels();
            ExternalLightingControl.SetActive(SupportsBuiltInKeyboard);
            _context?.Unload();
            _context = null;
            if (suspendedLegacy && !SupportsBuiltInKeyboard && WpfBackend.rgb is { } original) original.ApplyMode(original.KbHidMode);
            throw;
        }
        finally { Lifecycle.Release(); }
    }


    internal static bool ApplyDevice(string key, string stateJson)
    {
        if (_stopping || _backend?.ApplyDevice(key, stateJson) != true) return false;
        DeviceStateApplied?.Invoke(key, stateJson);
        if (!Program.UiAuditMode && !Program.LightingUiPreviewMode && !AppConfig.Is("tlr_lighting_enabled"))
        {
            AppConfig.Set("tlr_lighting_enabled", 1);
            AppConfig.Flush();
        }
        return true;
    }

    internal static bool SetKeyboardState(bool on, int brightness)
    {
        if (_stopping || _backend == null || !OwnsKeyboard) return false;
        var keyboard = _backend.GetDevices().FirstOrDefault(item => item.DriverId == "tongfang-hid-keyboard");
        if (keyboard == null) return false;
        var state = JsonNode.Parse(keyboard.StateJson)!.AsObject();
        state["Enabled"] = on;
        state["Brightness"] = Math.Clamp(brightness, 0, 100) / 100.0;
        return ApplyDevice(keyboard.Key, state.ToJsonString());
    }

    private static void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        try
        {
            if (e.Mode == PowerModes.Suspend) _backend?.Suspend();
            if (e.Mode == PowerModes.Resume) _backend?.Resume();
        }
        catch (Exception ex) { Logger.WriteLine("[tlr] 电源状态同步失败 " + ex.Message); }
    }

    internal static void SetPreviewVisible(object consumer, bool visible)
    {
        lock (PreviewConsumers)
        {
            if (visible) PreviewConsumers.Add(consumer); else PreviewConsumers.Remove(consumer);
            _backend?.SetPreviewVisible(PreviewConsumers.Count > 0);
        }
    }

    internal static void SyncPolicy() => _backend?.SetPolicy(AppConfig.Is("lighting_off_on_battery"),
        AppConfig.Get("lighting_idle_seconds", 0));

    internal static async Task StopAsync(bool shutdown = false)
    {
        if (shutdown) _stopping = true;
        await Lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            ExternalLightingControl.ApplyState = null;
            ExternalLightingControl.ApplyChannel = null;
            try
            {
                if (_backend != null)
                {
                    _backend.DevicesChanged -= RefreshChannelOwnership;
                    await _backend.DisposeAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                _backend = null;
                _context?.Unload();
                _context = null;
                ExternalLightingControl.SetActive(false);
                ExternalLightingControl.ClearChannels();
                lock (PreviewConsumers) PreviewConsumers.Clear();
                DeviceStateApplied = null;
            }
        }
        finally { Lifecycle.Release(); }
    }
}
