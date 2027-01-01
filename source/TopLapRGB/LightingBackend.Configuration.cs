using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TopLapRgb.Core;
using TopLapRgb.Host;

namespace MROToolkit.TopLapRGB;

public sealed partial class LightingBackend
{
    private readonly object _configurationGate = new();
    private static readonly JsonSerializerOptions PackJson = new(Json)
    { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public string GetGlobalState() => JsonSerializer.Serialize(_runtime?.GetGlobalStateSnapshot(), Json);

    public bool UpdateGlobalState(string patchJson)
    {
        lock (_configurationGate)
        {
            if (_runtime == null) return false;
            var state = JsonSerializer.SerializeToNode(_runtime.GetGlobalStateSnapshot(), Json)!.AsObject();
            var patch = JsonNode.Parse(patchJson)?.AsObject() ?? throw new InvalidDataException("配置为空");
            foreach (var pair in patch)
            {
                string key = state.Select(item => item.Key).FirstOrDefault(key => key.Equals(pair.Key, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("未知配置项");
                state[key] = pair.Value?.DeepClone();
            }
            var global = state.Deserialize<GlobalLightingState>(Json)!;
            _persistEnabled = true;
            _runtime.ApplyGlobalState(global);
            return true;
        }
    }

    private static EffectPackValidationResult ReadPack(string json)
    {
        if (!EffectPackValidator.TryValidate(Encoding.UTF8.GetBytes(json), out var result, out _, out string message))
            throw new InvalidDataException(message);
        return result!;
    }

    public string ValidateEffectPack(string json) => JsonSerializer.Serialize(ReadPack(json), PackJson);

    public string ExportEffectPack(string key, string name)
    {
        lock (_configurationGate)
        {
            var device = GetDevices().FirstOrDefault(item => item.Key == key)
                ?? throw new InvalidDataException("设备不可用");
            var state = JsonSerializer.Deserialize<DeviceLightingState>(device.StateJson, Json)!;
            if (state.ControlSource == DeviceControlSource.Firmware) throw new InvalidDataException("请先切换到软件灯效");
            var global = _runtime!.GetGlobalStateSnapshot();
            // 跟随设备导出主控图层。
            if (state.SyncMode is "linked" or "follow" && global.PrimaryDeviceKey != key)
            {
                var primary = GetDevices().FirstOrDefault(item => item.Key == global.PrimaryDeviceKey)
                    ?? throw new InvalidDataException("主控设备不可用");
                state = JsonSerializer.Deserialize<DeviceLightingState>(primary.StateJson, Json)!;
            }
            var usedGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var layer in state.Layers)
                if (layer.Params?.TryGetValue("groupColors", out string? colors) == true)
                    foreach (string token in colors.Split([';', ',']))
                        if (token.IndexOf('=') is int index && index > 0) usedGroups.Add(token[..index].Trim());
            var pack = new EffectPack
            {
                Format = EffectPackRules.Format, SchemaVersion = EffectPackRules.SchemaVersion,
                Meta = new() { Name = name }, Layers = state.Layers,
                Uses = EffectPackRules.ComputeUses(state.Layers),
                KeyGroups = global.KeyGroups.Where(group => usedGroups.Contains(group.Id)).ToList()
            };
            string json = JsonSerializer.Serialize(pack, PackJson);
            return JsonSerializer.Serialize(ReadPack(json).Pack, PackJson);
        }
    }

    public bool ImportEffectPack(string key, string json)
    {
        lock (_configurationGate)
        {
            var pack = ReadPack(json).Pack;
            var device = GetDevices().FirstOrDefault(item => item.Key == key && item.Attached && !item.Faulted);
            if (device == null || _runtime == null) return false;
            var caps = JsonNode.Parse(device.CapabilitiesJson)!;
            if (caps["SupportsLayers"]?.GetValue<bool>() != true) return false;
            var state = JsonSerializer.Deserialize<DeviceLightingState>(device.StateJson, Json)!;
            var global = _runtime.GetGlobalStateSnapshot();
            if (state.SyncMode is "linked" or "follow" && global.PrimaryDeviceKey != key)
                throw new InvalidDataException("请在主控设备导入，或先改为独立控制");
            var groups = global.KeyGroups.ToList();
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in pack.KeyGroups ?? [])
            {
                var existing = groups.FirstOrDefault(item => item.Name.Equals(group.Name, StringComparison.OrdinalIgnoreCase)
                    && item.KeyIds.SequenceEqual(group.KeyIds, StringComparer.OrdinalIgnoreCase));
                if (existing != null) { map[group.Id] = existing.Id; continue; }
                if (groups.Count >= KeyGroupRules.MaxGroups) throw new InvalidDataException("键组数量已达上限，请先清理键组");
                string oldId = group.Id;
                if (groups.Any(item => item.Id.Equals(group.Id, StringComparison.OrdinalIgnoreCase)))
                    group.Id = "mrt-" + Guid.NewGuid().ToString("N");
                map[oldId] = group.Id;
                groups.Add(group);
            }
            foreach (var layer in pack.Layers)
                if (layer.Params?.TryGetValue("groupColors", out string? colors) == true)
                    layer.Params["groupColors"] = string.Join(';', colors.Split(';').Select(token =>
                    {
                        int index = token.IndexOf('=');
                        return index > 0 && map.TryGetValue(token[..index].Trim(), out string? id) ? id + token[index..] : token;
                    }));
            global.KeyGroups = groups;
            state.Layers = pack.Layers;
            state.ControlSource = DeviceControlSource.Software;
            _persistEnabled = true;
            _runtime.ApplyGlobalState(global);
            return _runtime.ApplyDeviceState(key, state);
        }
    }
}
