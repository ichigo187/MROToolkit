using System;

namespace MROToolkit.Hardware;

internal sealed class BaolongdaFanBoostResponse(int targetRpm, int baselineFirst, int baselineSecond, bool takeoverVerified, bool requireFullSpeed = false)
{
	private int _consecutive;

	internal bool Observe(bool readOk, int firstRpm, int secondRpm)
	{
		bool matched = readOk && Matches(firstRpm, baselineFirst) && Matches(secondRpm, baselineSecond);
		_consecutive = matched ? _consecutive + 1 : 0;
		return _consecutive >= 2;
	}

	/// <summary>兼容机型的最低升速幅度。</summary>
	private const int MinResponseRpm = 120;

	private bool Matches(int rpm, int baseline)
	{
		if (requireFullSpeed)
		{
			// 6000 RPM 目标允许 5% 机械转速偏差，短暂起转不代表已满转。
			return rpm >= targetRpm * 95 / 100;
		}
		if (rpm <= 0)
		{
			return false;
		}
		if (takeoverVerified && rpm >= targetRpm * 9 / 10)
		{
			return true;
		}
		if (baseline <= 0)
		{
			return rpm >= MinResponseRpm * 10;
		}
		// 宝龙达升速本来就慢，看到 5%（至少 120 RPM）的抬升就算已经接管生效。
		return rpm - baseline >= Math.Max(MinResponseRpm, baseline / 20);
	}
}
