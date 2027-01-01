using System;

namespace MROToolkit.Gpu;

/// <summary>核显省电的模式判定与显卡模式联动策略。</summary>
internal static class IgpuSavingPolicy
{
	internal const int ModeOn = 0;
	internal const int ModeOff = 1;
	internal const int ModeAuto = 3;

	/// <summary>插电或连接外接显示器时关闭核显省电，仅在离电且无外接显示器时开启。</summary>
	internal static bool ShouldEnableInAuto(bool acOnline, bool externalDisplayActive)
	{
		return !acOnline && !externalDisplayActive;
	}

	/// <summary>切换到独显直连前是否需要关闭核显省电；自动模式同样需要退出。</summary>
	internal static bool ShouldDisableBeforeDirectMode(
		int targetGpuMode,
		int savingMode,
		bool localSilenceActive,
		bool localAutoSelected)
	{
		if (targetGpuMode != 2)
		{
			return false;
		}
		return localSilenceActive
			|| localAutoSelected
			|| savingMode == ModeOn
			|| savingMode == ModeAuto;
	}

	/// <summary>当前核显省电操作是否要求最终进入开启状态。</summary>
	internal static bool WantsEnable(string mode, bool acOnline, bool externalDisplayActive)
	{
		if (string.Equals(mode, "ON", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (string.Equals(mode, "AUTO", StringComparison.OrdinalIgnoreCase))
		{
			return ShouldEnableInAuto(acOnline, externalDisplayActive);
		}
		return false;
	}
}
