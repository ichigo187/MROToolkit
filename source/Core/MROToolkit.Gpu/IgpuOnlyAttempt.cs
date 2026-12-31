using System;
using MROToolkit.Helpers;

namespace MROToolkit.Gpu;

/// <summary>读取已有核显模式确认记录，并根据重启后的显示路由保存切换验证结果。</summary>
internal static class IgpuOnlyAttempt
{
	/// <summary>用户对「有没有集显模式这一档」的回答：yes / no / unknown（缺省视为 unknown）。</summary>
	internal const string AnswerKey = "igpu_only_answer";

	/// <summary>试过一次之后的结论：1 = 切过去了（以后一直显示），0 = 没切过去（以后隐藏）。缺省 = 没试过。</summary>
	internal const string VerifiedKey = "igpu_route_verified";

	/// <summary>「用户点了一次核显模式，等下次开机回读」的临时标记（只在一次重启的窗口内存在）。</summary>
	internal const string AttemptPendingKey = "igpu_attempt_pending";

	internal const string AnswerYes = "yes";

	internal const string AnswerNo = "no";



	/// <summary>
	/// 用户是否没有明确表态（历史记录缺少明确的支持确认）。
	/// 只有这一种情况下，界面上的核显模式按钮才是「猜」出来的。
	/// </summary>
	internal static bool AnswerIsUncertain
	{
		get
		{
			string answer = AppConfig.GetString(AnswerKey) ?? string.Empty;
			if (string.Equals(answer, AnswerYes, StringComparison.OrdinalIgnoreCase) || string.Equals(answer, AnswerNo, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			return true;
		}
	}

	/// <summary>已经试过一次并且回读到了结论（不管是成功还是失败）。</summary>
	internal static bool HasVerdict
	{
		get
		{
			return AppConfig.Get(VerifiedKey, -1) >= 0;
		}
	}

	/// <summary>试过一次并且真的切过去了。</summary>
	internal static bool TrySucceeded
	{
		get
		{
			return AppConfig.Get(VerifiedKey, -1) == 1;
		}
	}

	/// <summary>
	/// 用户在不确认的机型上点了一次「核显模式」（切换请求已发出、等重启生效）——记一笔，
	/// 等这次重启后的开机回读来给结论。
	/// </summary>
	internal static void MarkAttempt()
	{
		AppConfig.Set(AttemptPendingKey, 1);
		AppConfig.Flush();
		Logger.WriteLine("[igpu-d1] iGPU-only attempt marked pending; the real display route will be read back after this reboot");
	}

	/// <summary>
	/// 开机回读（由 GpuRestartVerifier.RunAfterBootAsync 在算出 verdict 后调用）。
	/// 目标档位不是 0（核显模式）说明用户重启前又改了主意——这次尝试作废，不写结论。
	/// </summary>
	internal static void RecordBootVerdict(int targetMode, GpuRestartVerdict verdict)
	{
		if (AppConfig.Get(AttemptPendingKey, 0) != 1)
		{
			return;
		}
		AppConfig.Set(AttemptPendingKey, 0);
		if (targetMode != 0)
		{
			AppConfig.Flush();
			Logger.WriteLine($"[igpu-d1] iGPU-only attempt superseded (pending target={targetMode}); nothing recorded");
			return;
		}
		int verified;
		switch (verdict)
		{
		case GpuRestartVerdict.Applied:
			verified = 1;
			break;
		case GpuRestartVerdict.NotApplied:
			verified = 0;
			break;
		default:
			// Unconfirmed / NotPending：这次回读拿不到结论（路由未知等）——不写结论，保持原样
			AppConfig.Flush();
			Logger.WriteLine($"[igpu-d1] iGPU-only attempt verdict={verdict}; no conclusion, nothing recorded");
			return;
		}
		AppConfig.Set(VerifiedKey, verified);
		AppConfig.Flush();
		Logger.WriteLine($"[igpu-d1] iGPU-only attempt verdict={verdict} -> igpu_route_verified={verified} ({(verified == 1 ? "iGPU-only works on this machine; keep the button" : "iGPU-only did not take effect; stop guessing and hide the button")})");
	}
}
