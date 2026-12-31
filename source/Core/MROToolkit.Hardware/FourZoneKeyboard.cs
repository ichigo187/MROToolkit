using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace MROToolkit.Hardware;

/// <summary>四分区键盘的 HID 灯效控制，颜色与效果报文在同一事务内提交。</summary>
internal static class FourZoneKeyboard
{
    private static readonly byte[] Brightness = [0, 8, 22, 36, 50];
    private static readonly byte[] Speed = [10, 7, 5, 3, 1];

    internal static bool IsDevice(ushort vendor, ushort product, ushort usagePage, int featureLength) =>
        vendor == 0x048D && product == 0xCE00 && usagePage == 0xFF12 && featureLength >= 9;

    internal static bool TryBuildReports(LightChannelSettings settings, bool on, int light, bool singleColorOnly,
        out IReadOnlyList<byte[]> reports)
    {
        var packets = new List<byte[]>();
        reports = packets;
        if (!on || light <= 0 || settings.Effect is "Off" or "None")
        {
            packets.Add([0, 8, 1, 0, 0, 0, 0, 0, 0]);
            packets.Add([0, 8, 2, 0xFF, 1, 50, 0, 0, 0]);
            return true;
        }
        byte effect = settings.Effect switch
        {
            "Single" => 1, "Breathing" => 2, "Wave" => 3,
            "Rainbow" => 5, "Flash" => 0x12, "Mix" => 0x13, _ => 0
        };
        if (effect == 0 || singleColorOnly && effect != 1) return false;
        byte colorIndex = 0;
        if (!singleColorOnly)
        {
            int[] colors = ResolveColors(settings);
            colorIndex = (byte)(colors.Length > 1 ? 8 : 1);
            for (int index = colors.Length - 1; index >= 0; index--)
            {
                Color color = Color.FromArgb(colors[index]);
                packets.Add([0, 20, 0, (byte)(index + 1), color.R, color.G, color.B, 0, 0]);
            }
        }
        byte direction = effect == 3 ? settings.Direction switch { "RightLeft" => (byte)2, _ => (byte)1 } : (byte)0;
        byte speed = effect is 1 or 5 ? (byte)5 : Speed[Math.Clamp(settings.Speed, 1, 5) - 1];
        // 最后一字节保持 0，交互调节仅写运行状态。
        packets.Add([0, 8, 2, effect, speed, Brightness[Math.Clamp(light, 0, 4)], colorIndex, direction, 0]);
        return true;
    }

    internal static int[] ResolveColors(LightChannelSettings settings) => settings.Effect switch
    {
        "Single" => settings.ZoneColors is { Length: 4 } zones ? zones :
            [settings.EffectiveColorArgb(), settings.EffectiveColorArgb(), settings.EffectiveColorArgb(), settings.EffectiveColorArgb()],
        "Breathing" => [settings.EffectiveColorArgb()],
        "Rainbow" => [Color.Red.ToArgb(), Color.Lime.ToArgb(), Color.Blue.ToArgb(), Color.FromArgb(139, 0, 255).ToArgb()],
        _ => settings.MixColors is { Length: 7 } mix ? mix : LightChannelSettings.DefaultMixColors
    };

    internal static Dictionary<string, object> BuildGcuColor(LightChannelSettings settings)
    {
        int[] colors = ResolveColors(settings);
        var color = KeyboardCtrlPayload.BuildColor(colors, colors.Length);
        color["isCircular"] = colors.Length > 1;
        return color;
    }

    internal static bool Apply(LightChannelSettings settings, bool on, int light, bool singleColorOnly)
    {
        if (Program.UiAuditMode || Program.LightingUiPreviewMode) return true;
        if (!TryBuildReports(settings, on, light, singleColorOnly, out var reports)) return false;
        EcTransactionGate.Enter();
        try
        {
            foreach (HidDeviceWin device in HidDeviceWin.Enumerate(0x048D))
            {
                using (device)
                {
                    if (!IsDevice(device.VendorID, device.ProductID, device.UsagePage, device.FeatureReportLength)) continue;
                    if (!device.Open()) continue;
                    bool enabled = on && light > 0 && settings.Effect is not ("Off" or "None");
                    if (!SetPowerGate(enabled)) return false;
                    bool ok = SendReports(reports, device.SetFeature);
                    Logger.WriteLine("[kbd-four-zone] effect=" + settings.Effect + " on=" + on + " light=" + light
                        + " result=" + (ok ? "sent" : "failed"));
                    return ok;
                }
            }
            return false;
        }
        catch (Exception ex)
        {
            Logger.WriteError("[kbd-four-zone] " + ex.GetType().Name + " " + ex.Message);
            return false;
        }
        finally
        {
            EcTransactionGate.Exit();
        }
    }

    /// <summary>仅修改键盘禁用位，保留亮度及其它电源状态位。</summary>
    private static bool SetPowerGate(bool on)
    {
        if (!AcpiDriverEc.TryReadByte(0x78C, out byte value)) return false;
        byte target = PowerGateValue(value, on);
        return target == value || AcpiDriverEc.TryWriteByte(0x78C, target);
    }

    internal static byte PowerGateValue(byte value, bool on) =>
        on ? (byte)(value & ~0x02) : (byte)(value | 0x02);

    internal static bool SendReports(IReadOnlyList<byte[]> reports, Func<byte[], bool> write)
    {
        foreach (byte[] report in reports)
        {
            if (!write(report)) return false;
            if (report[1] == 20) Thread.Sleep(1);
        }
        return true;
    }
}
