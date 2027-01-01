using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class WujieFanRestoreTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void FailedRestorePreservesSavedCurveAndEditorState(bool success, bool clearSaved)
    {
        FanCurveRestoreResult result = FanCurveRestorer.EcRestoreResult(success, clearSaved, FanCurveRestoreKind.EcTable, "");
        Assert.Equal(success && clearSaved, result.ClearSaved);
        Assert.Equal(success, result.ReloadFromHardware);
        Assert.Equal(success, result.Success);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestoreReleasesOnlyOwnedControlsAndStopsMaintenanceAfterConfirmation(bool confirmed)
    {
        var controller = new WujieFanEcController();
        Set(controller, "_running", true);
        Set(controller, "_tableActive", true);
        Set(controller, "_customModeSet", true);
        Set(controller, "_tableLatchBase", 0x02);
        Set(controller, "_tableIsolateBase", 0x12);
        bool Write(IReadOnlyList<EcWriteStep> writes, IReadOnlyList<EcVerifyStep> checks, out string detail)
        {
            Assert.Equal(new[] { 0x7C6, 0x7C5, 0x706 }, writes.Select(step => step.Address));
            Assert.Equal(new[] { 0x02, 0x12, 0x40 }, writes.Select(step => step.Value));
            Assert.Equal(writes.Select(step => (step.Address, step.Value)),
                checks.Select(step => (step.Address, step.Expected)));
            detail = confirmed ? "" : "回读失败";
            return confirmed;
        }

        Assert.Equal(confirmed, controller.TryReleaseFirmwareControl(Write, out _));
        Assert.Equal(!confirmed, controller.Running);
        Assert.Equal(!confirmed, Get<bool>(controller, "_tableActive"));
        Assert.Equal(!confirmed, Get<bool>(controller, "_customModeSet"));
    }

    private static void Set(WujieFanEcController controller, string field, object value) =>
        typeof(WujieFanEcController).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(controller, value);

    private static T Get<T>(WujieFanEcController controller, string field) =>
        (T)typeof(WujieFanEcController).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
}
