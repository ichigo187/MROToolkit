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
    internal static bool OwnsChannel(string topic) => ExternalLightingControl.OwnsChannel(topic);
    internal static bool Enabled => SupportsBuiltInKeyboard || AppConfig.Is("tlr_lighting_enabled");
    internal static ILightingBackend? Backend => _backend;
    internal static IReadOnlyList<LightingBackendDevice> Devices => _backend?.GetDevices() ?? [];
    internal static bool ImportEffectPack(string key, string json) => _backend?.ImportEffectPack(key, json) == true;
    internal static string ExportEffectPack(string key, string name) => _backend?.ExportEffectPack(key, name) ?? throw new InvalidOperationException("灯光组件未就绪");
    internal static string ValidateEffectPack(string json) => _backend?.ValidateEffectPack(json) ?? throw new InvalidOperationException("灯光组件未就绪");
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
            return TryGetKeyboardState(out _, out int brightness)
                ? brightness
                : WpfBackend.rgb?.Brightness ?? 100;
        }
    }

    internal static bool IsBuiltInKeyboard(LightingBackendDevice device)
    {
        if (!string.Equals(device.Topic, LightingTopics.Keyboard, StringComparison.Ordinal)) return false;
        try
        {
            var caps = JsonNode.Parse(device.CapabilitiesJson)?.AsObject();
            return caps?["IsBuiltIn"]?.GetValue<bool>() == true
                && string.Equals(caps?["FormFactor"]?.GetValue<string>(), "Keyboard", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static LightingBackendDevice? FindBuiltInKeyboard() =>
        _backend?.GetDevices().FirstOrDefault(IsBuiltInKeyboard);

    private static bool HasNativeEffects(LightingBackendDevice device)
    {
        try
        {
            return JsonNode.Parse(device.CapabilitiesJson)?["NativeEffects"] is JsonObject { Count: > 0 };
        }
        catch
        {
            return false;
        }
    }

    internal static bool TryGetKeyboardState(out bool enabled, out int brightness)
    {
        enabled = false;
        brightness = 0;
        LightingBackendDevice? keyboard = FindBuiltInKeyboard();
        if (keyboard == null) return false;
        try
        {
            var state = JsonNode.Parse(keyboard.StateJson)?.AsObject();
            if (state == null) return false;
            enabled = state["Enabled"]?.GetValue<bool>() ?? false;
            brightness = (int)Math.Round((state["Brightness"]?.GetValue<double>() ?? 0) * 100);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static int SavedKeyboardBrightness()
    {
        if (LightingSettingsStore.TryLoad(LightingTopics.Keyboard, out var saved))
        {
            int percent = saved.BrightnessPct >= 0 ? saved.BrightnessPct : saved.Light * 25;
            if (percent > 0) return Math.Clamp(percent, 1, 100);
        }
        return 25;
    }

    private static double NormalizeKeyboardBrightness(int brightness, bool turningOn)
    {
        double value = brightness > 4 ? brightness / 100.0 : brightness / 4.0;
        if (turningOn && value <= 0) value = SavedKeyboardBrightness() / 100.0;
        return Math.Clamp(value, 0, 1);
    }

    private static string MapHidMode(int mode) => mode switch
    {
        0 => "breathing", 1 or 18 => "wave", 2 or 23 => "sparkle", 3 => "reactive-key",
        4 => "vortex", 5 => "lightning", 6 => "fire", 7 or 8 => "rain", 10 or 19 => "ripple",
        11 => "audio-viz", 20 => "marquee", 21 => "flow", _ => "static-solid"
    };

    private static string MapKeyboardEffect(string? effect, bool native)
    {
        if (native)
        {
            return effect switch
            {
                "Single" or "static" or "static-solid" => "static",
                "Breathing" or "breathing" => "breathing",
                "Rainbow" or "Manual" or "Mix" or "ColorMarquee" or "rainbow" or "color-cycle" => "color-cycle",
                _ => "static"
            };
        }
        if (effect?.StartsWith("hid:", StringComparison.OrdinalIgnoreCase) == true
            && int.TryParse(effect.AsSpan(4), out int mode))
            return MapHidMode(mode);
        return effect switch
        {
            "Single" or "static" or "static-solid" => "static-solid",
            "Breathing" or "breathing" => "breathing",
            "Rainbow" or "Manual" or "Mix" or "ColorMarquee" or "rainbow" or "color-cycle" => "rainbow",
            "Wave" or "wave" => "wave",
            "Ripple" or "Impact" or "ripple" => "ripple",
            "Raindrop" or "rain" => "rain",
            "Reactive" or "reactive-key" => "reactive-key",
            "Spark" or "Sparkle" or "Flash" or "sparkle" => "sparkle",
            "Marquee" or "marquee" => "marquee",
            "Vortex" or "vortex" => "vortex",
            "Lightning" or "lightning" => "lightning",
            "Fire" or "fire" => "fire",
            "Flow" or "Thinking" or "flow" => "flow",
            "Audio" or "AudioViz" or "audio-viz" => "audio-viz",
            "Scan" or "scan" => "scan",
            "Beam" or "beam" => "beam",
            "Heatmap" or "heatmap" => "heatmap",
            "CustomFrame" or "CustomPaint" or "custom-paint" => "custom-paint",
            _ => "static-solid"
        };
    }

    internal static bool ApplyKeyboardIntent(SetKeyboardIntent intent)
    {
        if (_stopping || _backend == null || !OwnsKeyboard) return false;
        LightingBackendDevice? keyboard = FindBuiltInKeyboard();
        if (keyboard == null) return false;
        try
        {
            var state = JsonNode.Parse(keyboard.StateJson)?.AsObject();
            if (state == null) return false;
            bool native = HasNativeEffects(keyboard);
            state["Enabled"] = intent.On;
            state["Brightness"] = NormalizeKeyboardBrightness(intent.Light, intent.On);
            state["ControlSource"] = native ? "Native" : "Software";
            var layers = state["Layers"] as JsonArray;
            if (layers == null)
            {
                layers = [];
                state["Layers"] = layers;
            }
            var layer = layers.OfType<JsonObject>().FirstOrDefault();
            if (layer == null)
            {
                layer = new JsonObject();
                layers.Insert(0, layer);
            }
            if (layer["Id"] == null) layer["Id"] = "mrt-keyboard";
            layer["Effect"] = MapKeyboardEffect(intent.Effect, native);
            layer["Visible"] = true;
            if (layer["Blend"] == null) layer["Blend"] = "Normal";
            if (layer["Opacity"] == null) layer["Opacity"] = 1;
            var parameters = layer["Params"] as JsonObject ?? new JsonObject();
            parameters["color"] = $"#{intent.ColorArgb & 0xFFFFFF:X6}";
            parameters["colorMode"] = "single";
            if (intent.Speed > 0)
                parameters["speed"] = Math.Clamp(intent.Speed / 4.0, 0, 1)
                    .ToString(System.Globalization.CultureInfo.InvariantCulture);
            layer["Params"] = parameters;
            return ApplyDevice(keyboard.Key, state.ToJsonString());
        }
        catch (Exception ex)
        {
            Logger.WriteLine("[tlr] 键盘意图应用失败 " + ex.Message);
            return false;
        }
    }

    internal static bool ApplyKeyboardEffect(string effect, bool on)
    {
        if (_stopping || _backend == null || !OwnsKeyboard) return false;
        LightingBackendDevice? keyboard = FindBuiltInKeyboard();
        if (keyboard == null) return false;
        try
        {
            var state = JsonNode.Parse(keyboard.StateJson)?.AsObject();
            if (state == null) return false;
            bool native = HasNativeEffects(keyboard);
            state["Enabled"] = on;
            if (on && (state["Brightness"]?.GetValue<double>() ?? 0) <= 0)
                state["Brightness"] = NormalizeKeyboardBrightness(0, true);
            state["ControlSource"] = native ? "Native" : "Software";
            var layers = state["Layers"] as JsonArray;
            if (layers == null)
            {
                layers = [];
                state["Layers"] = layers;
            }
            var layer = layers.OfType<JsonObject>().FirstOrDefault();
            if (layer == null)
            {
                layer = new JsonObject();
                layers.Insert(0, layer);
            }
            if (layer["Id"] == null) layer["Id"] = "mrt-keyboard";
            layer["Effect"] = MapKeyboardEffect(effect, native);
            layer["Visible"] = true;
            if (layer["Blend"] == null) layer["Blend"] = "Normal";
            if (layer["Opacity"] == null) layer["Opacity"] = 1;
            if (layer["Params"] is not JsonObject)
                layer["Params"] = new JsonObject { ["color"] = "#ffffff", ["colorMode"] = "single" };
            return ApplyDevice(keyboard.Key, state.ToJsonString());
        }
        catch (Exception ex)
        {
            Logger.WriteLine("[tlr] 键盘灯效应用失败 " + ex.Message);
            return false;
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
        bool powerOn = LightingState.ResolveSwitchWithoutReadback(saved.PowerExplicit, saved.PowerOn);
        double brightness = Math.Clamp((saved.BrightnessPct >= 0 ? saved.BrightnessPct : saved.Light * 25) / 100.0, 0, 1);
        if (powerOn && brightness <= 0) brightness = SavedKeyboardBrightness() / 100.0;
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            Enabled = powerOn, ControlSource = "Software", Brightness = brightness,
            Layers = new[] { new { Id = "mrt-keyboard", Effect = MapKeyboardEffect(saved.Effect, false), Visible = true, Blend = "Normal", Opacity = 1,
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
        LightingBackendDevice? keyboard = FindBuiltInKeyboard();
        if (keyboard == null) return false;
        try
        {
            var state = JsonNode.Parse(keyboard.StateJson)?.AsObject();
            if (state == null) return false;
            state["Enabled"] = on;
            state["Brightness"] = NormalizeKeyboardBrightness(brightness, on);
            state["ControlSource"] = HasNativeEffects(keyboard) ? "Native" : "Software";
            return ApplyDevice(keyboard.Key, state.ToJsonString());
        }
        catch (Exception ex)
        {
            Logger.WriteLine("[tlr] 键盘开关应用失败 " + ex.Message);
            return false;
        }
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
