using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

/// <summary>
/// 显卡遥测子进程中的原生模块存活检查。
/// 基址变化时停止使用缓存函数，交由子进程会话重建恢复。
/// 模块检查只查询进程加载器，不进入驱动；崩溃隔离由进程边界保证。
/// </summary>
internal static class NativeDriverGuard
{
	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
	private static extern nint GetModuleHandleW(string lpModuleName);

	private static readonly object _sync = new object();

	private static readonly Dictionary<string, nint> _baseline = new Dictionary<string, nint>(StringComparer.OrdinalIgnoreCase);

	/// <summary>查询模块当前加载基址；0 = 未加载/已被卸载。只走 kernel32，不进入驱动。</summary>
	internal static nint Query(string moduleName)
	{
		if (string.IsNullOrEmpty(moduleName))
		{
			return 0;
		}
		try
		{
			return GetModuleHandleW(moduleName);
		}
		catch
		{
			return 0;
		}
	}

	/// <summary>记录基线（模块名 → 初始化成功时的基址）。基址为 0 表示这次拿不到句柄，记 0（等价于「无法守卫」）。</summary>
	internal static void Remember(string moduleName, nint baseAddress)
	{
		if (string.IsNullOrEmpty(moduleName))
		{
			return;
		}
		lock (_sync)
		{
			_baseline[moduleName] = baseAddress;
		}
	}

	internal static void Forget(string moduleName)
	{
		if (string.IsNullOrEmpty(moduleName))
		{
			return;
		}
		lock (_sync)
		{
			_baseline.Remove(moduleName);
		}
	}

	internal static bool TryGetBaseline(string moduleName, out nint baseline)
	{
		baseline = 0;
		if (string.IsNullOrEmpty(moduleName))
		{
			return false;
		}
		lock (_sync)
		{
			return _baseline.TryGetValue(moduleName, out baseline);
		}
	}

	/// <summary>
	/// 已记录非 0 基线，而当前基址为 0（模块已被卸载）或与基线不同（被重载到别的基址）
	/// ⇒ 之前缓存的导出函数地址/设备句柄全部失效，绝不能再调用。
	/// </summary>
	internal static bool IsStale(string moduleName, out nint current)
	{
		current = Query(moduleName);
		if (!TryGetBaseline(moduleName, out nint baseline) || baseline == 0)
		{
			return false;
		}
		return current != baseline;
	}
}
