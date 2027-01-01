using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MROToolkit.Contracts;

public sealed record LightingBackendOptions(string ComponentDirectory, string StatePath, string Board,
    bool AllowTongfangKeyboard, bool VirtualOnly, Action<string> Log, bool OffOnBattery = false,
    bool AllowTongfangAuxiliary = false, string[]? ControlledDevices = null, string? InitialKeyboardStateJson = null);

public sealed record LightingBackendDevice(string Key, string DriverId, string Name, string LayoutJson, string StateJson,
    bool Attached, bool Faulted, string Topic = "Keyboard/Ctrl", string CapabilitiesJson = "{}", bool Controlled = true,
    string FirmwareJson = "{}", string FirmwareCapabilitiesJson = "{}");

/// <summary>原生灯光界面与独立加载的灯效运行时之间的边界。</summary>
public interface ILightingBackend : IAsyncDisposable
{
    event Action? DevicesChanged;
    void Start(LightingBackendOptions options);
    IReadOnlyList<LightingBackendDevice> GetDevices();
    bool ApplyDevice(string key, string stateJson);
    bool SetDeviceControl(string key, bool controlled);
    bool RequestReconnect(string key) => false;
    bool ApplyFirmwarePreset(string key, string presetId, string parametersJson) => false;
    byte[]? GetFrame(string key);
    void SetPreviewVisible(bool visible);
    void Trigger(string key, int index, bool pressed);
    void Suspend();
    void Resume();
    void SetPolicy(bool offOnBattery, int idleSeconds);
    string GetGlobalState() => "{}";
    bool UpdateGlobalState(string patchJson) => false;
    string ValidateEffectPack(string json) => throw new NotSupportedException();
    string ExportEffectPack(string key, string name) => throw new NotSupportedException();
    bool ImportEffectPack(string key, string json) => false;
}
