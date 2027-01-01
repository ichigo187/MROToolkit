using System;
using System.Threading;

namespace MROToolkit.Hardware;

/// <summary>EC 心跳及 16 点表共用的低频、单次调度。后台事务忙时直接避让。</summary>
internal static class RuntimeControlMaintenance
{
    internal const int HeartbeatIntervalMs = 5000;
    internal const int FanTableIntervalMs = 30000;
    private static readonly object Gate = new();
    private static Session? _session;
    private static int _activeTick;
    private static readonly ManualResetEventSlim Idle = new(true);

    private sealed class Session
    {
        internal readonly MechrevoHw Hardware;
        internal Timer? Timer;
        internal long NextFanCheck = Environment.TickCount64 + FanTableIntervalMs;
        internal Session(MechrevoHw hardware) => Hardware = hardware;
    }

    internal static bool CanUseEc(bool tongfang, bool ecMode, bool readOnly, bool preview) =>
        tongfang && ecMode && !readOnly && !preview;

    internal static bool CanMaintainTable(bool ecAllowed, bool customActive, bool sixteenPoint,
        bool curveEnabled, bool fanBoost, bool applying) =>
        ecAllowed && customActive && sixteenPoint && curveEnabled && !fanBoost && !applying;

    internal static bool EcAllowed(MechrevoHw hw) => !hw.ControlSessionDisposed && CanUseEc(hw.IsTongfangFamily,
        TongfangEcControl.Enabled, Helpers.OfficialConsoleIsolation.EcReadOnly, Program.UiAuditMode);

    internal static bool TableMaintenanceAllowed(MechrevoHw hw) =>
        !hw.ControlSessionDisposed && !Helpers.OfficialConsoleIsolation.EcReadOnly
        && !Program.UiAuditMode
        && (EcAllowed(hw) || WujieFanEcController.SoftwareFanActive);

    internal static void Start(MechrevoHw? hw)
    {
        if (hw == null || !TableMaintenanceAllowed(hw)) return;
        lock (Gate)
        {
            if (_session?.Hardware == hw) return;
            _session?.Timer?.Dispose();
            var session = new Session(hw);
            _session = session;
            session.Timer = new Timer(_ => Tick(session), null, HeartbeatIntervalMs, Timeout.Infinite);
        }
    }

    internal static void Stop(MechrevoHw hw)
    {
        lock (Gate)
        {
            if (_session?.Hardware != hw) return;
            _session.Timer?.Dispose();
            _session = null;
        }
        Idle.Wait(TimeSpan.FromSeconds(5));
    }

    private static void Tick(Session session)
    {
        try
        {
            if (!ReferenceEquals(Volatile.Read(ref _session), session)) return;
            if (!TableMaintenanceAllowed(session.Hardware))
            {
                Stop(session.Hardware);
                return;
            }
            if (!EcTransactionGate.TryEnter()) return;
            if (Interlocked.Increment(ref _activeTick) == 1) Idle.Reset();
            try
            {
                if (!ReferenceEquals(Volatile.Read(ref _session), session)) return;
                if (EcAllowed(session.Hardware)) TongfangEcControl.MaintainEcHeartbeat();
                long now = Environment.TickCount64;
                if (now < session.NextFanCheck) return;
                session.NextFanCheck = now + FanTableIntervalMs;
                MechrevoHw hw = session.Hardware;
                if (!CanMaintainTable(TableMaintenanceAllowed(hw), hw.IsSoftwareCustomModeActive,
                    !EcFanFivePoint.InUse, true, hw.FanBoost || MechrevoHw.FanBoostActive,
                    Mode.PerfModeService.Instance?.MaintenanceBusy == true)) return;
                if (WujieFanEcController.SoftwareFanActive)
                    WujieFanEcController.MaintainActiveTable();
                else
                    NucFanTable.MaintainActiveTable(hw);
            }
            finally
            {
                if (Interlocked.Decrement(ref _activeTick) == 0) Idle.Set();
                EcTransactionGate.Exit();
            }
        }
        catch (Exception ex)
        {
            Logger.WriteErrorIfChanged("runtime-control-maintenance", "[control] 后台维护失败：" + ex.Message);
        }
        finally
        {
            lock (Gate)
            {
                if (ReferenceEquals(_session, session))
                    session.Timer?.Change(HeartbeatIntervalMs, Timeout.Infinite);
            }
        }
    }
}
