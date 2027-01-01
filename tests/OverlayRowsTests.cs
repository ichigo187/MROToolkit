using System.Linq;
using MROToolkit.Monitoring;
using Xunit;

namespace MROToolkit.Tests;

public sealed class OverlayRowsTests
{
    [Fact]
    public void ExistingCountAndOrderMigrateToExplicitRows()
    {
        string[][] rows = OverlayLayout.Rows(null, "cpu,gpu,fps", 2);
        Assert.Equal(new[] { "cpu", "gpu" }, rows[0]);
        Assert.Equal(4, rows.Length);
        Assert.Equal(OverlayLayout.DefaultGroups.Length, rows.SelectMany(row => row).Distinct().Count());
    }

    [Fact]
    public void SavedRowsNormalizeUnknownDuplicatesAndPreserveHiddenCategories()
    {
        string[][] rows = OverlayLayout.Rows("fps,gpu;cpu;gpu,unknown;;ram", null);
        Assert.Equal(new[] { "fps", "gpu" }, rows[0]);
        Assert.Equal(new[] { "cpu" }, rows[1]);
        Assert.Equal(OverlayLayout.DefaultGroups.Length, rows.SelectMany(row => row).Count());
        Assert.Equal(OverlayLayout.SerializeRows(rows),
            OverlayLayout.SerializeRows(OverlayLayout.Rows(OverlayLayout.SerializeRows(rows), null)));
    }

    [Fact]
    public void DroppingIntoAnotherRowRemovesEmptySourceRow()
    {
        string[][] result = OverlayLayout.MoveGroup([["fps"], ["cpu", "gpu"]], "fps", 1, 1, false);
        Assert.Single(result);
        Assert.Equal(new[] { "cpu", "fps", "gpu" }, result[0]);
    }

    [Fact]
    public void SameRowInsertionsAccountForRemovedSourcePosition()
    {
        string[][] rows = [["fps", "cpu", "gpu"]];
        var result = OverlayLayout.MoveGroup(rows, "fps", 0, 3, false);
        Assert.Equal(new[] { "cpu", "gpu", "fps" }, result[0]);
        result = OverlayLayout.MoveGroup(rows, "gpu", 0, 0, false);
        Assert.Equal(new[] { "gpu", "fps", "cpu" }, result[0]);
        Assert.Equal(new[] { "fps", "cpu", "gpu" }, rows[0]);
    }

    [Theory]
    [InlineData(0, "gpu;fps,cpu")]
    [InlineData(1, "fps,cpu;gpu")]
    public void DropAtRowBoundaryCreatesIndependentRow(int row, string expected)
    {
        string[][] result = OverlayLayout.MoveGroup([["fps", "cpu", "gpu"]], "gpu", row, 0, true);
        Assert.Equal(expected, OverlayLayout.SerializeRows(result));
    }

    [Fact]
    public void AllGroupsCanShareOneRowAndSurviveReopening()
    {
        string[][] rows = OverlayLayout.Rows(null, null);
        foreach (string group in OverlayLayout.DefaultGroups.Skip(1))
            rows = OverlayLayout.MoveGroup(rows, group, 0, rows[0].Length, false);
        Assert.Single(rows);
        Assert.Equal(OverlayLayout.DefaultGroups, OverlayLayout.Rows(OverlayLayout.SerializeRows(rows), null)[0]);
    }
}
