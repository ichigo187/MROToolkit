using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using MROToolkit.Contracts;
using TopLapRgb.Core;
using TopLapRgb.Drivers.Langtu;
using TopLapRgb.Drivers.Rk;
using TopLapRgb.Drivers.Tongfang;
using TopLapRgb.Host;
using TopLapRgb.Platform.Windows;
using TopLapRgb.Platform.Windows.LampArray;

namespace MROToolkit.TopLapRGB;

public sealed partial class LightingBackend : ILightingBackend
{
    public event Action? DevicesChanged;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly ConcurrentDictionary<int, byte[]> _frames = new();
    private readonly ConcurrentDictionary<string, int> _indices = new(StringComparer.Ordinal);
    private readonly List<IDeviceDriverEntry> _drivers = [];
    private readonly ConcurrentBag<ILightingDevice> _devices = [];
    private readonly ConcurrentDictionary<string, OptionalLightingDevice> _optionalDevices = new(StringComparer.Ordinal);
    private readonly Dictionary<string, KeyboardLayout> _layouts = new(StringComparer.Ordinal);
    private TopLapRgbRuntime? _runtime;
    private RawInputKeyboard? _input;
    private WasapiLoopbackAudioSource? _audio;
    private OnDemandScreenSampleSource? _screen;
    private volatile bool _previewVisible;
    private volatile bool _persistEnabled;
    private LightingBackendOptions? _options;
    private int _disposed;

    public void Start(LightingBackendOptions options)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_runtime != null) throw new InvalidOperationException("Lighting backend already started.");
        _options = options;
        try
        {
            var layout = LoadLayout(options.Board.Trim().Equals("LAPKC71F", StringComparison.OrdinalIgnoreCase)
                ? "tongfang-gm5-ansi-85" : "tongfang-ansi-101");
            var opened = new List<RuntimeDeviceOptions>();
            if (!options.VirtualOnly)
            {
                if (options.AllowTongfangKeyboard) _drivers.Add(new TongfangDriverEntry(options.Log));
                if (options.AllowTongfangAuxiliary) _drivers.Add(new IteAuxDriverEntry(options.Log));
                _drivers.Add(new LangtuDriverEntry());
                _drivers.Add(new RkDriverEntry());
                _drivers.Add(new LampArrayDriverEntry());
                opened.AddRange(Discover(null, layout));
                _input = new RawInputKeyboard(opened.FirstOrDefault(item => item.Device?.Capabilities.FormFactor == DeviceFormFactor.Keyboard)?.Layout ?? layout);
                _input.Start();
                WasapiLoopbackAudioSource.TryCreate(out _audio, out _);
                OnDemandScreenSampleSource.TryCreate(out _screen, out _, log: options.Log);
            }
            if (options.VirtualOnly) opened.Add(new RuntimeDeviceOptions { Layout = layout });
            bool saved = File.Exists(options.StatePath);
            _persistEnabled = saved;
            var document = HotkeyConfigJson.ReadStateDocument(options.StatePath, options.Log,
                opened.Where(item => item.Device != null).Select(item => item.Device!.Key.Value).ToArray());
            foreach (var item in opened)
            {
                string key = item.Device?.Key.Value ?? "default";
                if (saved && document.Devices.ContainsKey(key)) continue;
                bool keyboard = item.Device?.Capabilities.FormFactor == DeviceFormFactor.Keyboard;
                if (keyboard && item.Device?.DriverId == "tongfang-hid-keyboard" && options.InitialKeyboardStateJson != null)
                {
                    var initial = JsonSerializer.Deserialize<DeviceLightingState>(options.InitialKeyboardStateJson, Json)!;
                    initial.LayoutId = item.Layout.Id;
                    document.Devices[key] = initial;
                }
                else document.Devices[key] = new DeviceLightingState
                {
                    Enabled = keyboard, LayoutId = item.Layout.Id,
                    ControlSource = DeviceControlSource.Software,
                    Layers = item.Device?.Capabilities.NativeEffects is { Count: > 0 }
                        ? [new LayerState { Id = "mrt-native", Effect = "static-solid", Params = new() { ["color"] = "#ffffff", ["speed"] = "0.5" } }]
                        : DefaultState.Create().Layers
                };
            }
            if (!saved && options.OffOnBattery) document.Global.DcPolicy = DcPolicy.Off;
            _runtime = new TopLapRgbRuntime(new TopLapRgbRuntimeOptions
            {
                State = document, Devices = opened, RawInput = _input, Audio = _audio, Screen = _screen,
                Power = options.VirtualOnly ? null : new SystemPowerStatusMonitor(),
                Idle = options.VirtualOnly ? null : new GlobalIdleMonitor(),
                FrameDemand = () => _previewVisible,
                DeviceDiscoverer = options.VirtualOnly ? null : path => Discover(path, layout),
                HardwareRecoverer = options.VirtualOnly ? null : Recover,
                InterfacePathFilter = path => _drivers.Any(driver => driver.InterfacePathFilter(path)),
                StatePersistAsync = (state, token) =>
                {
                    token.ThrowIfCancellationRequested();
                    if (!_persistEnabled) return Task.CompletedTask;
                    HotkeyConfigJson.WriteStateFile(options.StatePath, state, null);
                    return Task.CompletedTask;
                },
                Log = options.Log
            });
            _runtime.FrameRendered += OnFrame;
            _runtime.DevicesChanged += _ => DevicesChanged?.Invoke();
            _runtime.DeviceStateChanged += _ => DevicesChanged?.Invoke();
            _runtime.Start();
        }
        catch
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }
    }

    private KeyboardLayout LoadLayout(string id)
    {
        if (_layouts.TryGetValue(id, out var layout)) return layout;
        layout = KeyboardLayout.LoadFile(Path.Combine(_options!.ComponentDirectory, "layouts", id + ".json"));
        _layouts.Add(id, layout);
        return layout;
    }

    private IReadOnlyList<RuntimeDeviceOptions> Discover(string? path, KeyboardLayout fallback)
    {
        var found = new List<RuntimeDeviceOptions>();
        foreach (var driver in _drivers)
        {
            if (path != null && !driver.InterfacePathFilter(path)) continue;
            var layout = driver.UsesFixedLayout ? LoadLayout(driver.DefaultLayoutId) : fallback;
            var opened = new List<ILightingDevice>();
            driver.TryOpen(layout, opened, out string detail);
            if (opened.Count == 0) _options!.Log("[tlr] " + driver.DriverId + " " + detail);
            foreach (var device in opened)
            {
                ILightingDevice controlledDevice = device;
                if (device.Capabilities.FormFactor != DeviceFormFactor.Keyboard)
                {
                    var optional = device is INativeEffectDevice
                        ? new OptionalNativeLightingDevice(device) : new OptionalLightingDevice(device);
                    optional.SetControl(_options!.ControlledDevices?.Contains(device.Key.Value, StringComparer.Ordinal) == true);
                    _optionalDevices[device.Key.Value] = optional;
                    controlledDevice = optional;
                }
                _devices.Add(controlledDevice);
                var selectedLayout = device.Capabilities.FormFactor == DeviceFormFactor.LampArray
                    || device.Capabilities.NativeEffects is { Count: > 0 }
                    ? KeyboardLayout.CreateLinearZones("lamp-array-" + device.Capabilities.ZoneCount, "LampArray", device.Capabilities.ZoneCount)
                    : layout;
                found.Add(new RuntimeDeviceOptions { Device = controlledDevice, Layout = selectedLayout, Firmware = controlledDevice.Firmware });
            }
        }
        return found;
    }

    private HardwareRecoveryResult? Recover(ILightingDevice previous)
    {
        var driver = _drivers.FirstOrDefault(item => item.DriverId == previous.DriverId
            || item is IteAuxDriverEntry && previous.DriverId.StartsWith("tongfang-ite-", StringComparison.Ordinal));
        if (driver == null) return null;
        var layout = _runtime?.GetDeviceViews().FirstOrDefault(item => item.DeviceKey == previous.Key.Value)?.Layout;
        if (layout == null) return null;
        var opened = new List<ILightingDevice>();
        driver.TryOpen(layout, opened, out _);
        var replacement = opened.FirstOrDefault(item => item.Key == previous.Key);
        foreach (var device in opened)
        {
            if (ReferenceEquals(device, replacement)) _devices.Add(device);
            else device.Dispose();
        }
        if (replacement == null) return null;
        if (_optionalDevices.TryGetValue(previous.Key.Value, out var old))
        {
            OptionalLightingDevice guarded = replacement is INativeEffectDevice
                ? new OptionalNativeLightingDevice(replacement) : new OptionalLightingDevice(replacement);
            guarded.SetControl(old.Controlled);
            _optionalDevices[previous.Key.Value] = guarded;
            return new HardwareRecoveryResult(guarded);
        }
        return new HardwareRecoveryResult(replacement);
    }

    public bool RequestReconnect(string key) => _runtime?.RequestHardwareReconnect(key) == FirmwareOperationStatus.Ok;

    public IReadOnlyList<LightingBackendDevice> GetDevices()
    {
        var views = _runtime?.GetDeviceViews() ?? [];
        foreach (var device in views) _indices[device.DeviceKey] = device.DevIdx;
        return views.Select(device => new LightingBackendDevice(device.DeviceKey, device.DriverId,
            device.State.Alias ?? device.Capabilities.DefaultName ?? device.Layout.Name,
            SerializeLayout(device.Layout), JsonSerializer.Serialize(device.State, Json), device.Attached, device.Faulted,
            DeviceTopic(device.DriverId, device.Capabilities.FormFactor, device.DeviceKey),
            JsonSerializer.Serialize(device.Capabilities, Json),
            !_optionalDevices.TryGetValue(device.DeviceKey, out var optional) || optional.Controlled,
            JsonSerializer.Serialize(device.Firmware.State, Json),
            JsonSerializer.Serialize(device.Firmware.Capabilities, Json))).ToArray();
    }

    public bool ApplyFirmwarePreset(string key, string presetId, string parametersJson)
    {
        var parameters = JsonSerializer.Deserialize<FirmwareEffectParams>(parametersJson, Json);
        _persistEnabled = true;
        if (_runtime?.SwitchFirmwarePreset(key, presetId, parameters, persist: false) != FirmwareOperationStatus.Ok)
        {
            return false;
        }
        DevicesChanged?.Invoke();
        return true;
    }

    private static string DeviceTopic(string driver, DeviceFormFactor form, string key) => driver switch
    {
        "tongfang-ite-lightbar" => "HidLightbar/Ctrl",
        "tongfang-ite-logo" => "HidLightbar_Logo/Ctrl",
        "tongfang-ite-hinge" => "HidLightbar_Hinge/Ctrl",
        _ => form is DeviceFormFactor.Keyboard or DeviceFormFactor.Other ? "Keyboard/Ctrl" : "ExternalLighting/" + key
    };

    public bool SetDeviceControl(string key, bool controlled) =>
        _optionalDevices.TryGetValue(key, out var device) && device.SetControl(controlled);

    private static string SerializeLayout(KeyboardLayout layout)
    {
        return JsonSerializer.Serialize(new
            {
                layout.Id, layout.Name, layout.Width, layout.Height,
                CoordOrigin = "topLeft",
                Leds = layout.Leds.Select(led => new
                {
                    led.Index, led.Id, led.Label,
                    X = (led.X - led.Width / 2) * layout.Width,
                    Y = (led.Y - led.Height / 2) * layout.Height,
                    Width = led.Width * layout.Width, Height = led.Height * layout.Height,
                    led.Zone
                })
            }, Json);
    }

    public bool ApplyDevice(string key, string stateJson)
    {
        var state = JsonSerializer.Deserialize<DeviceLightingState>(stateJson, Json)
            ?? throw new InvalidDataException("Invalid lighting state.");
        _persistEnabled = true;
        return _runtime?.ApplyDeviceState(key, state) == true;
    }

    public byte[]? GetFrame(string key)
    {
        return _indices.TryGetValue(key, out int index) && _frames.TryGetValue(index, out var frame) ? frame : null;
    }

    private void OnFrame(int index, int epoch, ReadOnlyMemory<RgbColor> frame)
    {
        var bytes = new byte[frame.Length * 3];
        for (int i = 0; i < frame.Length; i++)
        {
            bytes[i * 3] = frame.Span[i].R;
            bytes[i * 3 + 1] = frame.Span[i].G;
            bytes[i * 3 + 2] = frame.Span[i].B;
        }
        _frames[index] = bytes;
    }

    public void SetPreviewVisible(bool visible) => _previewVisible = visible;
    public void Trigger(string key, int index, bool pressed) => _runtime?.Trigger(key, index, pressed);
    public void Suspend() => _runtime?.SuspendOutput();
    public void Resume() => _runtime?.ResumeOutput();
    public void SetPolicy(bool offOnBattery, int idleSeconds)
    {
        if (_runtime == null) return;
        var global = _runtime.GetGlobalStateSnapshot();
        var policy = offOnBattery ? DcPolicy.Off : DcPolicy.PowerSave;
        int timeout = Math.Clamp(idleSeconds, 0, 86400);
        if (global.DcPolicy == policy && global.IdleTimeoutSeconds == timeout) return;
        global.DcPolicy = policy;
        global.IdleTimeoutSeconds = timeout;
        global.IdleAction = LightingOptions.IdleActionOff;
        _runtime.ApplyGlobalState(global);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try
        {
            if (_runtime != null)
            {
                _runtime.FrameRendered -= OnFrame;
                await _runtime.StopAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _input?.Dispose();
            _audio?.Dispose();
            _screen?.Dispose();
            foreach (var device in _devices.Distinct()) device.Dispose();
            foreach (var driver in _drivers.OfType<IDisposable>()) driver.Dispose();
            _frames.Clear();
            _runtime = null;
        }
    }
}
