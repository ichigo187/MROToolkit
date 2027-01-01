using System;

namespace MROToolkit.Hardware;

internal static partial class XingyaoPmc2
{
	internal static bool CanControlFans => XingyaoFanProfile.Current != null;

	internal sealed class FanConnection : IDisposable
	{
		private const byte FanQuery = 0xD5;
		private readonly XingyaoFanProfile _profile;
		private readonly XingyaoInpOut _inpOut;

		internal string Channel => "InpOutx64";

		private FanConnection(XingyaoInpOut inpOut, XingyaoFanProfile profile)
		{
			_inpOut = inpOut;
			_profile = profile;
		}

		internal static FanConnection Open(bool downloadIfMissing)
		{
			XingyaoFanProfile profile = XingyaoFanProfile.Current
				?? throw new NotSupportedException("当前机型与固件没有可用的星耀风扇曲线配置");
			return new FanConnection(XingyaoInpOut.GetOrLoad(downloadIfMissing), profile);
		}

		internal bool TryReadRpm(out int main, out int secondary, out string detail)
		{
			int first = 0;
			int second = 0;
			bool ok = WithPmcLock((out string note) =>
			{
				return TryReadRpm(_inpOut, 0x19, 0x18, out first, out note)
					&& TryReadRpm(_inpOut, 0x17, 0x16, out second, out note);
			}, out detail);
			main = first;
			secondary = second;
			return ok;
		}

		internal bool TrySetRpm(int main, int secondary, out string detail) =>
			WithPmcLock((out string note) =>
			{
				if (Helpers.OfficialConsoleIsolation.EcReadOnly)
				{
					note = "官方控制台未接管，当前只读";
					return false;
				}
				if (main < _profile.MainMinRpm || main > _profile.MainMaxRpm || main % XingyaoFanProfile.RpmStep != 0
					|| secondary < _profile.SecondaryMinRpm || secondary > _profile.SecondaryMaxRpm
					|| secondary % XingyaoFanProfile.RpmStep != 0)
				{
					note = "星耀风扇目标转速越界";
					return false;
				}
				XingyaoInpOut inpOut = _inpOut;
				if (!Get(inpOut, 0xE7, 0x11, out byte mode, out note))
					return false;
				if (mode < 1 || mode > 3)
				{
					note = "星耀风扇当前固件模式不支持软件接管";
					return false;
				}
				return Send(inpOut, 0xD7, (byte)(main / XingyaoFanProfile.RpmStep), out note)
					&& Send(inpOut, 0xD8, (byte)(secondary / XingyaoFanProfile.RpmStep), out note);
			}, out detail);

		internal bool TryRestoreAuto(out string detail) =>
			WithPmcLock((out string note) => Send(_inpOut, FanQuery, 0x10, out note), out detail);

		private static bool TryReadRpm(XingyaoInpOut inpOut, byte highSelector, byte lowSelector, out int rpm, out string detail)
		{
			rpm = 0;
			for (int attempt = 0; attempt < 3; attempt++)
			{
				if (!Get(inpOut, FanQuery, highSelector, out byte high, out detail)
					|| !Get(inpOut, FanQuery, lowSelector, out byte low, out detail)
					|| !Get(inpOut, FanQuery, highSelector, out byte confirm, out detail))
					return false;
				if (high == confirm)
				{
					rpm = (high << 8) | low;
					if (rpm <= 16000)
						return true;
					break;
				}
			}
			detail = "星耀风扇转速读数无效";
			return false;
		}

		public void Dispose() { }
	}
}
