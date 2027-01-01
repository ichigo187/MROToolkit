using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TopLapRgb.Core;

namespace MROToolkit.Desktop;

public partial class LightingConsoleView
{
    private void BuildLayerList()
    {
        LayerList.Children.Clear();
        for (int index = 0; index < CurrentState.Layers.Count; index++)
        {
            PreviewLayer layer = CurrentState.Layers[index];
            EffectItem? item = FindEffect(layer.Effect.Id);
            var content = new StackPanel();
            var select = MakeButton(item?.Name ?? layer.Effect.Name, L("编辑此图层", "Edit layer"), () => SelectLayer(layer));
            select.HorizontalContentAlignment = HorizontalAlignment.Left;
            select.FontWeight = FontWeights.SemiBold;
            content.Children.Add(select);
            var info = new TextBlock
            {
                Text = (index == CurrentState.Layers.Count - 1 ? L("主灯效", "Main") : L("叠加灯效", "Overlay"))
                    + $" · {BlendName(layer.Blend)} · {layer.Opacity:0}%",
                FontSize = 11, Margin = new Thickness(2, 5, 0, 7)
            };
            info.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            content.Children.Add(info);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            var visible = new CheckBox { Content = L("显示", "Visible"), IsChecked = layer.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            visible.Click += (_, _) => { layer.Enabled = visible.IsChecked == true; UpdatePreview(); };
            actions.Children.Add(visible);
            Button up = MakeButton("↑", L("上移", "Move up"), () => MoveLayer(layer, -1));
            up.IsEnabled = index > 0;
            Button down = MakeButton("↓", L("下移", "Move down"), () => MoveLayer(layer, 1));
            down.IsEnabled = index < CurrentState.Layers.Count - 1;
            Button remove = MakeButton("×", L("删除图层", "Delete layer"), () => DeleteLayer(layer));
            remove.IsEnabled = CurrentState.Layers.Count > 1;
            foreach (Button button in new[] { up, down, remove })
            {
                button.Padding = new Thickness(7, 3, 7, 3);
                button.Margin = new Thickness(0, 0, 4, 0);
                actions.Children.Add(button);
            }
            content.Children.Add(actions);
            var card = new Border
            {
                Child = content, Padding = new Thickness(8), CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8)
            };
            bool selected = ReferenceEquals(layer, CurrentLayer);
            card.SetResourceReference(Border.BackgroundProperty, selected ? "LightingPreviewSelectedBrush" : "LightingPreviewControlBrush");
            card.SetResourceReference(Border.BorderBrushProperty, selected ? "AccentBrush" : "LightingPreviewLineBrush");
            LayerList.Children.Add(card);
        }
    }

    private void SelectLayer(PreviewLayer layer)
    {
        ReleasePreviewKey();
        CurrentState.Selected = layer;
        _editingMask = false;
        RefreshEditor();
    }

    private void AddLayer_Click(object sender, RoutedEventArgs e) => AddOverlay(CurrentLayer.Effect.Id);

    private void AddOverlay(string effectId)
    {
        if (_device != LightingDeviceKind.Keyboard) return;
        if (Preview.SingleZone) return;
        ReleasePreviewKey();
        var layer = new PreviewLayer(effectId) { Blend = BlendMode.Add, Opacity = 75 };
        CurrentState.Layers.Insert(0, layer);
        CurrentState.Selected = layer;
        _editingMask = false;
        RefreshEditor();
        SetStatus(L("叠加灯效已添加", "Overlay added"));
    }

    private void MoveLayer(PreviewLayer layer, int offset)
    {
        int index = CurrentState.Layers.IndexOf(layer);
        int destination = index + offset;
        if (destination < 0 || destination >= CurrentState.Layers.Count) return;
        CurrentState.Layers.RemoveAt(index);
        CurrentState.Layers.Insert(destination, layer);
        RefreshEditor();
    }

    private void DeleteLayer(PreviewLayer layer)
    {
        if (CurrentState.Layers.Count <= 1) return;
        ReleasePreviewKey();
        CurrentState.Layers.Remove(layer);
        if (ReferenceEquals(CurrentLayer, layer)) CurrentState.Selected = CurrentState.Layers[^1];
        _editingMask = false;
        RefreshEditor();
        SetStatus(L("图层已删除", "Layer deleted"));
    }

    private void Blend_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || BlendSelector.SelectedItem is not ListBoxItem { Tag: BlendMode mode }) return;
        CurrentLayer.Blend = mode;
        BuildLayerList();
        UpdatePreview();
    }

    private void Opacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        CurrentLayer.Opacity = Math.Round(OpacitySlider.Value);
        BuildLayerList();
        UpdatePreview();
    }

    private void LumaKey_Click(object sender, RoutedEventArgs e)
    {
        CurrentLayer.LumaKey = LumaKeySwitch.IsChecked == true;
        UpdatePreview();
    }

    private void MaskEdit_Click(object sender, RoutedEventArgs e)
    {
        ReleasePreviewKey();
        _editingMask = MaskEditButton.IsChecked == true;
        Preview.EditingSelection = _editingMask;
        UpdateSelectionCount();
    }

    private void MaskAll_Click(object sender, RoutedEventArgs e) => SetMask(null);

    private void MaskInvert_Click(object sender, RoutedEventArgs e)
    {
        HashSet<int>? previous = CurrentLayer.Mask;
        SetMask(Enumerable.Range(0, _effectPoints.Length).Where(i => previous is not null && !previous.Contains(i)).ToHashSet());
    }

    private void MaskClear_Click(object sender, RoutedEventArgs e) => SetMask([]);

    private void SetMask(HashSet<int>? mask)
    {
        CurrentLayer.Mask = mask;
        Preview.SelectionMask = mask;
        UpdateSelectionCount();
        UpdatePreview();
    }

    private void UpdateSelectionCount()
    {
        SelectionCount.Text = L($"作用按键 {CurrentLayer.Mask?.Count ?? _effectPoints.Length}/{_effectPoints.Length}",
            $"Selected keys {CurrentLayer.Mask?.Count ?? _effectPoints.Length}/{_effectPoints.Length}");
        MaskEditButton.Content = _editingMask ? L("完成选区", "Finish selection") : L("编辑选区", "Edit selection");
        Preview.ToolTip = _editingMask ? L("点击键帽添加或移出当前图层的作用范围", "Click keys to edit the layer selection") : null;
    }

    private void BuildZones()
    {
        ZonePanel.Children.Clear();
        if (_device != LightingDeviceKind.Keyboard) return;
        foreach (IGrouping<int, LedPoint> zone in _effectPoints.Where(p => p.Zone >= 0).GroupBy(p => p.Zone))
        {
            string title = zone.Key switch
            {
                0 => L("主键区", "Main"), 1 => L("功能键", "Function"),
                2 => L("方向键", "Arrows"), 3 => L("数字键", "Numpad"), _ => L($"分区 {zone.Key}", $"Zone {zone.Key}")
            };
            int[] indices = zone.Select(point => point.Index).ToArray();
            var button = MakeButton(title, title, () =>
            {
                HashSet<int> next = CurrentLayer.Mask is null ? [] : new(CurrentLayer.Mask);
                bool remove = indices.All(next.Contains);
                foreach (int index in indices)
                {
                    if (remove) next.Remove(index);
                    else next.Add(index);
                }
                SetMask(next);
            });
            button.Margin = new Thickness(0, 0, 4, 4);
            ZonePanel.Children.Add(button);
        }
    }
}
