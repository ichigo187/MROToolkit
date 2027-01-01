using System;

namespace MROToolkit.Hardware;

/// <summary>双风扇连续两次满足转速条件后确认强冷生效。</summary>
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

    /// <summary>40 系满速确认线为 5800 RPM，30 系采用其目标转速的 95%。</summary>
    private int FullSpeedThreshold => targetRpm == BaolongdaProfile.FanTrueMaxUnits40Series * 100
        ? 5800 : targetRpm * 95 / 100;

	private bool Matches(int rpm, int baseline)
	{
		if (requireFullSpeed)
		{
			return rpm >= FullSpeedThreshold;
		}
		if (rpm <= 0)
		{
			return false;
		}
		// 已达满速确认线时直接通过，接管已确认时允许达到目标的 90%。
		if (rpm >= FullSpeedThreshold || takeoverVerified && rpm >= targetRpm * 9 / 10)
		{
			return true;
		}
		if (baseline <= 0)
		{
			return rpm >= MinResponseRpm * 10;
		}
		// 其余情况按升速幅度确认：至少增加基线的 5% 或 120 RPM。
		return rpm - baseline >= Math.Max(MinResponseRpm, baseline / 20);
	}
}
