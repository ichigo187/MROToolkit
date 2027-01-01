using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MROToolkit.Desktop.Resources;
using MROToolkit.Monitoring;

namespace MROToolkit.Desktop;

public partial class SettingsWindow
{
    private const string OverlayGroupDragFormat = "MROToolkit.OverlayGroup";
    private Point _overlayDragOrigin;
    private string? _overlayDragGroup;

    private void RefreshOverlayPreviewTheme() => RenderOverlayPreview(SelectedItemMask());

    private void RenderOverlayPreview(int mask)
    {
        if (OverlayPreviewRows == null) return;
        OverlayPreviewRows.Children.Clear();
        bool dark = OverlayWindow.OverlayIsDark;
        Color background = dark ? Color.FromRgb(11, 13, 16) : Color.FromRgb(246, 247, 249);
        background.A = (byte)Math.Round(Math.Clamp(AppConfig.Get("overlay_opacity", 72), 30, 100) * 2.55);
        OverlayPreviewCard.Background = new SolidColorBrush(background);
        OverlayPreviewCard.BorderBrush = new SolidColorBrush(dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(50, 0, 0, 0));
        string[][] rows = OverlayWindow.SavedGroupRows();
        bool any = false;
        for (int row = 0; row < rows.Length; row++)
        {
            string[] visible = rows[row].Where(group => OverlayLayout.Items(group).Any(item => (mask & item) != 0)).ToArray();
            if (visible.Length == 0) continue;
            any = true;
            OverlayPreviewRows.Children.Add(CreateOverlayRowGap(row));
            OverlayPreviewRows.Children.Add(CreateOverlayPreviewRow(rows[row], visible, row, mask));
        }
        if (any) OverlayPreviewRows.Children.Add(CreateOverlayRowGap(rows.Length));
        else OverlayPreviewRows.Children.Add(new TextBlock
        {
            Text = WpfStrings.L("请先选择显示项目", "Select metrics to display"),
            Foreground = dark ? Brushes.White : Brushes.Black, Margin = new Thickness(6)
        });
    }

    private Border CreateOverlayPreviewRow(string[] groups, string[] visible, int row, int mask)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string group in visible)
        {
            var values = new Dictionary<int, TextBlock>();
            var contents = OverlayWindow.CreateMetricGroup(group, mask, values, panel.Children.Count > 0);
            foreach (var pair in values) pair.Value.Text = OverlayPreviewValue(pair.Key);
            var tile = new Border
            {
                Child = contents, Background = Brushes.Transparent, Padding = new Thickness(0, 3, 0, 3),
                Cursor = Cursors.SizeAll, Tag = group, ToolTip = OverlayWindow.GroupLabel(group)
            };
            tile.PreviewMouseLeftButtonDown += (_, e) =>
            {
                _overlayDragOrigin = e.GetPosition(tile);
                _overlayDragGroup = group;
            };
            tile.MouseMove += (_, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || _overlayDragGroup != group) return;
                Point position = e.GetPosition(tile);
                if (Math.Abs(position.X - _overlayDragOrigin.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(position.Y - _overlayDragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                _overlayDragGroup = null;
                DragDrop.DoDragDrop(tile, new DataObject(OverlayGroupDragFormat, group), DragDropEffects.Move);
            };
            panel.Children.Add(tile);
        }
        var marker = new Border
        {
            Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        marker.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        var surface = new Grid();
        surface.Children.Add(panel);
        surface.Children.Add(marker);
        var target = new Border { Child = surface, Background = Brushes.Transparent, AllowDrop = true, MinHeight = 28 };
        target.DragOver += (_, e) =>
        {
            if (!e.Data.GetDataPresent(OverlayGroupDragFormat)) return;
            int position = OverlayPreviewInsertion(panel, e.GetPosition(panel).X);
            double x = position < panel.Children.Count
                ? ((UIElement)panel.Children[position]).TranslatePoint(new Point(), panel).X : panel.ActualWidth;
            marker.Margin = new Thickness(Math.Max(0, x - 1), 0, 0, 0);
            marker.Visibility = Visibility.Visible;
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        };
        target.DragLeave += (_, _) => marker.Visibility = Visibility.Collapsed;
        target.Drop += (_, e) =>
        {
            if (e.Data.GetData(OverlayGroupDragFormat) is not string group) return;
            int position = OverlayPreviewInsertion(panel, e.GetPosition(panel).X);
            int originalPosition = position < visible.Length ? Array.IndexOf(groups, visible[position]) : groups.Length;
            CommitOverlayDrop(group, row, originalPosition, false);
            e.Handled = true;
        };
        return target;
    }

    private Border CreateOverlayRowGap(int row)
    {
        var line = new Border { Height = 2, Opacity = 0.18 };
        line.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        var gap = new Border
        {
            Child = line, Height = 12, Background = Brushes.Transparent, AllowDrop = true,
            ToolTip = WpfStrings.L("放在此处另起一行", "Drop here to start a new row")
        };
        gap.DragOver += (_, e) =>
        {
            if (!e.Data.GetDataPresent(OverlayGroupDragFormat)) return;
            line.Opacity = 1;
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        };
        gap.DragLeave += (_, _) => line.Opacity = 0.18;
        gap.Drop += (_, e) =>
        {
            if (e.Data.GetData(OverlayGroupDragFormat) is not string group) return;
            CommitOverlayDrop(group, row, 0, true);
            e.Handled = true;
        };
        return gap;
    }

    private static int OverlayPreviewInsertion(StackPanel panel, double x)
    {
        for (int index = 0; index < panel.Children.Count; index++)
        {
            var child = (FrameworkElement)panel.Children[index];
            if (x < child.TranslatePoint(new Point(), panel).X + child.ActualWidth / 2) return index;
        }
        return panel.Children.Count;
    }

    private void CommitOverlayDrop(string group, int row, int position, bool newRow)
    {
        string[][] rows = OverlayLayout.MoveGroup(OverlayWindow.SavedGroupRows(), group, row, position, newRow);
        AppConfig.Set("overlay_group_rows", OverlayLayout.SerializeRows(rows));
        AppConfig.Set("overlay_group_order", string.Join(",", rows.SelectMany(items => items)));
        AppConfig.Remove("overlay_groups_per_row");
        AppConfig.Remove("overlay_single_line");
        AppConfig.Flush();
        int mask = SelectedItemMask();
        RenderOverlayItems(mask);
        _owner?.RefreshOverlayLayout();
    }

    private static string OverlayPreviewValue(int item) => item switch
    {
        OverlayWindow.ItemFps => "144", OverlayWindow.ItemDisplayFps => "288 Disp",
        OverlayWindow.ItemLowFps => "102 Low", OverlayWindow.ItemFrameTime => "6.9 ms",
        OverlayWindow.ItemCpuUsage => "27%", OverlayWindow.ItemGpuUsage => "96%",
        OverlayWindow.ItemCpuTemp => "63°", OverlayWindow.ItemGpuTemp => "71°",
        OverlayWindow.ItemCpuFreq => "4.2G", OverlayWindow.ItemGpuFreq => "1.8G",
        OverlayWindow.ItemCpuPower => "34.0W", OverlayWindow.ItemGpuPower => "110.0W",
        OverlayWindow.ItemCpuRpm => "2800", OverlayWindow.ItemGpuRpm => "3200",
        OverlayWindow.ItemCpuDuty => "35%", OverlayWindow.ItemGpuDuty => "40%",
        OverlayWindow.ItemCpuMemory => "15.5 GB", OverlayWindow.ItemGpuMemory => "4.0 GB",
        OverlayWindow.ItemDownload => "↓ 12.5 MB/s", OverlayWindow.ItemUpload => "↑ 512 KB/s",
        OverlayWindow.ItemBattery => "80%", OverlayWindow.ItemClock => "12:34:56", _ => "—"
    };
}
