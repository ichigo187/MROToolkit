using System;
using System.Runtime.InteropServices;

namespace MROToolkit.Hardware;

/// <summary>同方平台 BIOS 高级菜单开关的 UEFI 变量读写。</summary>
internal static class UefiBiosMenu
{
    private const string Guid = "{9F33F85C-13CA-4FD1-9C4A-96217722C593}";
    private const int SupportOffset = 0x6E;
    private const int SwitchOffset = 0x6F;
    private const int MemorySwitchOffset = 0x33;
    private const int MemorySupportOffset = 0x60;
    private const int ApVersionOffset = 0x43;
    private const int BufferSize = 512;
    private const string MagicDoorVariable = "OemMagicDoor";
    private static readonly string[] Variables = { "OemMagicVariable", "UniWillVariable" };

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFirmwareEnvironmentVariable(string name, string guid, byte[] buffer, uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetFirmwareEnvironmentVariable(string name, string guid, byte[] buffer, uint size);

    internal static bool IsSupported(out bool enabled)
    {
        enabled = false;
        if (!IsTongfang()) return false;
        if (!TryRead(out VariableData variable, out enabled, out _)) return false;
        return SupportsAny(variable);
    }

    internal static bool TrySet(bool enable, out bool enabled, out string detail)
    {
        enabled = false;
        detail = "";
        if (!IsTongfang())
        {
            detail = "非同方模具";
            return false;
        }
        if (!TryRead(out VariableData current, out _, out detail)) return false;
        bool cpuSupported = CpuSupported(current);
        bool memorySupported = MemorySupported(current);
        if (!cpuSupported && !memorySupported)
        {
            detail = "固件未声明 BIOS 高级菜单支持";
            return false;
        }

        byte target = enable ? (byte)1 : (byte)0;
        if (cpuSupported) current.Data[SwitchOffset] = target;
        if (memorySupported) current.Data[MemorySwitchOffset] = target;
        if (RequiresMagicDoor(current) && !OpenMagicDoor())
        {
            detail = "50 系列 OemMagicDoor 写入失败 Win32=" + Marshal.GetLastWin32Error();
            return false;
        }
        if (!SetFirmwareEnvironmentVariable(current.Name, Guid, current.Data, (uint)current.Length))
        {
            detail = "写入 UEFI 变量失败 Win32=" + Marshal.GetLastWin32Error();
            return false;
        }
        if (!TryRead(out VariableData readback, out enabled, out detail)
            || !MatchesRequested(readback.Data, readback.Length, cpuSupported, memorySupported, enable))
        {
            detail = "写入后回读未确认" + (string.IsNullOrEmpty(detail) ? "" : "：" + detail);
            return false;
        }
        detail = $"UEFI {current.Name} CPU={(cpuSupported ? target.ToString() : "不支持")} 内存={(memorySupported ? target.ToString() : "不支持")}";
        return true;
    }

    private static bool TryRead(out VariableData variable, out bool enabled, out string detail)
    {
        variable = default;
        enabled = false;
        detail = "";
        if (!TryEnablePrivilege(out detail)) return false;
        foreach (string name in Variables)
        {
            byte[] data = new byte[BufferSize];
            uint length = GetFirmwareEnvironmentVariable(name, Guid, data, (uint)data.Length);
            if (length <= MemorySupportOffset) continue;
            var candidate = new VariableData(name, data, (int)length);
            if (!SupportsAny(candidate)) continue;
            enabled = ReadEnabled(candidate);
            variable = candidate;
            return true;
        }
        detail = "UEFI BIOS 变量不存在";
        return false;
    }

    private static bool IsTongfang() => BackendRouter.CurrentIdentity.TongfangFamily;

    private static bool CpuSupported(VariableData variable) =>
        variable.Length > SwitchOffset && variable.Data[SupportOffset] == 1;

    private static bool MemorySupported(VariableData variable) =>
        variable.Length > MemorySupportOffset && variable.Data[MemorySupportOffset] == 1;

    private static bool SupportsAny(VariableData variable) => CpuSupported(variable) || MemorySupported(variable);

    internal static bool MatchesRequested(byte[] data, int length, bool cpuSupported, bool memorySupported, bool enable)
    {
        byte target = enable ? (byte)1 : (byte)0;
        return (cpuSupported || memorySupported) && length <= data.Length
            && (!cpuSupported || length > SwitchOffset && data[SupportOffset] == 1 && data[SwitchOffset] == target)
            && (!memorySupported || length > MemorySupportOffset && data[MemorySupportOffset] == 1 && data[MemorySwitchOffset] == target);
    }

    private static bool ReadEnabled(VariableData variable)
    {
        bool cpu = !CpuSupported(variable) || variable.Length > SwitchOffset && variable.Data[SwitchOffset] == 1;
        bool memory = !MemorySupported(variable) || variable.Length > MemorySwitchOffset && variable.Data[MemorySwitchOffset] == 1;
        return SupportsAny(variable) && cpu && memory;
    }

    private static bool RequiresMagicDoor(VariableData variable) =>
        string.Equals(variable.Name, "OemMagicVariable", StringComparison.OrdinalIgnoreCase)
        || variable.Length > ApVersionOffset && variable.Data[ApVersionOffset] >= 25;

    private static bool OpenMagicDoor()
    {
        byte[] value = [1];
        return SetFirmwareEnvironmentVariable(MagicDoorVariable, Guid, value, 1);
    }

    private static bool TryEnablePrivilege(out string detail)
    {
        detail = "";
        if (!OpenProcessToken(GetCurrentProcess(), 0x0028, out IntPtr token))
        {
            detail = "无法打开进程令牌";
            return false;
        }
        try
        {
            if (!LookupPrivilegeValue(null, "SeSystemEnvironmentPrivilege", out Luid luid))
            {
                detail = "无法取得 UEFI 写入权限";
                return false;
            }
            TokenPrivileges privileges = new() { Count = 1, Luid = luid, Attributes = 2 };
            if (!AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero))
            {
                detail = "无法启用 UEFI 写入权限";
                return false;
            }
            return true;
        }
        finally { CloseHandle(token); }
    }

    private readonly record struct VariableData(string Name, byte[] Data, int Length);

    [StructLayout(LayoutKind.Sequential)] private struct Luid { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] private struct TokenPrivileges { public uint Count; public Luid Luid; public uint Attributes; }
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool LookupPrivilegeValue(string? system, string name, out Luid luid);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivileges state, uint length, IntPtr previous, IntPtr returned);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
}
