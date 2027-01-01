using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using MROToolkit.Desktop.Resources;
using MROToolkit.Desktop.Services;

namespace MROToolkit.Desktop;

public partial class CpuTuningWindow
{
    private static readonly CpuTuningOption[] IntelVoltageFields =
    [
        new("intel-core", "CpuTuneCore", CpuTuningService.IntelVoltageMinMv, CpuTuningService.IntelVoltageMaxMv, "mV", null, false),
        new("intel-cache", "CpuTuneCache", CpuTuningService.IntelVoltageMinMv, CpuTuningService.IntelVoltageMaxMv, "mV", null, false),
        new("intel-p-ratio", "intel-p-ratio", 8, 58, "×", null, false),
        new("intel-e-ratio", "intel-e-ratio", 8, 41, "×", null, false),
        new("intel-ring-ratio", "intel-ring-ratio", 4, 45, "×", null, false),
        new("intel-vr-current", "intel-vr-current", 1, 300, "A", null, false)
    ];

    private static readonly decimal[] PreviewOriginalOffsets = [-40m, -25m, 58m, 41m, 45m, 0m];
    private decimal[]? _intelPreviewOffsets;
    private readonly Dictionary<string, int> _intelPreviewSaved = new();
    private bool _intelPreviewAutoApply;
    private IntelVoltageRow[] _intelRows = [];
    private bool _intelVoltageBusy;
    private bool _intelXtuBlocked;
    private bool _intelHasChanges;

    private IReadOnlyDictionary<string, int> IntelSavedOffsets => _intelPreviewOffsets != null
        ? _intelPreviewSaved : CpuTuningService.LoadSavedIntelVoltage();

    private void InitializeIntelVoltage(bool preview)
    {
        Width = 680;
        Height = 900;
        MinWidth = 535;
        MinHeight = 380;
        OptionsPanel.Visibility = Visibility.Collapsed;
        Grid.SetRow(TuningActions, 2);
        TuningActions.Margin = new Thickness(0, 8, 0, 0);
        SaveSnapshotButton.Content = WpfStrings.L("保存", "Save");
        LoadSnapshotButton.Content = WpfStrings.L("应用存档", "Apply saved");
        SaveSnapshotButton.IsEnabled = false;
        LoadSnapshotButton.IsEnabled = false;
        AutoApplyCheck.IsEnabled = false;
        IntelVoltagePanel.Visibility = Visibility.Visible;
        IntelVoltageRefreshButton.Visibility = Visibility.Visible;
        IntelVoltageRefreshButton.Content = WpfStrings.L("刷新", "Refresh");
        ResetButton.Content = WpfStrings.L("恢复原值", "Restore original");
        ResetButton.IsEnabled = false;
        IntelVoltageHeading.Text = WpfStrings.L("Intel 电压偏移", "Intel voltage offsets");
        IntelVoltageHeading.Visibility = Visibility.Visible;
        CpuTuningHeading.Text = WpfStrings.L("Intel 处理器调节", "Intel processor tuning");
        IntelClockHeading.Text = WpfStrings.L("频率上限", "Frequency limits");
        IntelCurrentHeading.Text = WpfStrings.L("电流限制", "Current limit");
        IntelVoltageHint.Text = WpfStrings.L(
            "仅应用已修改的项目。倍率上限保留原有低频档位，保存后可用于开机自动应用。",
            "Only edited controls are applied. Ratio limits retain lower original ratios. Save settings to apply them at startup.");
        if (preview)
        {
            Title += WpfStrings.L(" · Intel 界面预览", " · Intel UI preview");
            IntelPreviewText.Text = WpfStrings.L("界面预览 · 电压和存档均为模拟数据", "UI preview · Offsets and saved settings are simulated");
            IntelPreviewBanner.Visibility = Visibility.Visible;
            _intelPreviewOffsets = (decimal[])PreviewOriginalOffsets.Clone();
            RenderIntelPreview();
            return;
        }
        if (!_embedded)
        {
            Loaded += async (_, _) => await UpdateIntelVoltageAsync();
        }
    }

    private async void IntelVoltageApply_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: IntelVoltageRow row } && row.CanApply)
        {
            await UpdateIntelVoltageAsync(row);
        }
    }

    private async void IntelVoltageRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (_intelPreviewOffsets != null || !await HandleConflictAsync()) await UpdateIntelVoltageAsync();
    }

    private async Task UpdateIntelVoltageAsync(IntelVoltageRow? row = null, bool restore = false, bool applySaved = false)
    {
        if (_intelVoltageBusy)
        {
            return;
        }
        string? appliedId = row?.Id;
        if (_intelPreviewOffsets is { } preview)
        {
            if (restore)
            {
                PreviewOriginalOffsets.CopyTo(preview, 0);
                _intelPreviewSaved.Clear();
                foreach (IntelVoltageRow previousRow in _intelRows) previousRow.Edited = false;
            }
            else if (applySaved)
            {
                foreach (IntelVoltageRow previousRow in _intelRows) previousRow.Edited = false;
                for (int i = 0; i < IntelVoltageFields.Length; i++)
                {
                    if (_intelPreviewSaved.TryGetValue(IntelVoltageFields[i].Id, out int offset))
                    {
                        preview[i] = offset;
                    }
                }
            }
            else if (row is { CanApply: true })
            {
                int index = Array.FindIndex(IntelVoltageFields, field => field.Id == row.Id);
                preview[index] = row.SliderValue;
                _intelPreviewSaved[row.Id] = row.SliderValue;
            }
            RenderIntelPreview(appliedId);
            if (restore)
            {
                ShowLiveStatus(WpfStrings.L("已恢复原值并清除存档（预览）。", "Original offsets restored and settings cleared (preview)."));
            }
            else if (applySaved)
            {
                ShowLiveStatus(WpfStrings.L("已应用存档（预览）。", "Saved offsets applied (preview)."));
            }
            else if (row != null)
            {
                ShowLiveStatus(WpfStrings.L("已应用并保存（预览）。", "Applied and saved (preview)."));
            }
            else
            {
                ClearTransientStatus(StatusText);
            }
            return;
        }

        _intelVoltageBusy = true;
        IntelVoltagePanel.IsEnabled = false;
        IntelVoltageRefreshButton.IsEnabled = false;
        ResetButton.IsEnabled = false;
        SaveSnapshotButton.IsEnabled = false;
        LoadSnapshotButton.IsEnabled = false;
        AutoApplyCheck.IsEnabled = false;
        ShowLiveStatus(WpfStrings.L("正在读取 Intel 调节参数…", "Reading Intel tuning settings…"));
        try
        {
            string? id = row?.Id;
            int offset = row?.SliderValue ?? 0;
            var (probe, changed, result) = await Task.Run(() =>
            {
                CpuTuningResult? change = restore ? CpuTuningService.ResetAll()
                    : applySaved ? CpuTuningService.ApplySavedIntelVoltage()
                    : id != null ? CpuTuningService.ApplyAndSaveIntelVoltage(id, offset) : null;
                return (CpuTuningService.ProbeIntelVoltage(), CpuTuningService.HasChanges, change);
            });
            RenderIntelVoltage(probe, changed,
                result is { Success: true, Verified: true } ? appliedId : null,
                useCurrent: result is { Success: true, Verified: true } && (restore || applySaved));
            if (result != null && await HandleConflictAsync()) return;
            if (result is not null && !IsIntelXtuBlocked(probe.StatusKey))
            {
                string summary = !result.Verified
                    ? WpfStrings.L("调节未完成。", "The operation did not complete.")
                    : !result.Success
                        ? WpfStrings.L("参数已写入，存档更新失败。", "Settings applied, but saving failed.")
                        : restore
                            ? WpfStrings.L("已恢复原值并清除存档。", "Original offsets restored and saved settings cleared.")
                            : applySaved
                                ? WpfStrings.L("已应用存档并确认。", "Saved offsets applied and verified.")
                                : WpfStrings.L("已应用并保存。", "Applied and saved.");
                ShowLiveStatus(summary, result.Detail);
            }
        }
        catch (Exception ex)
        {
            RenderIntelVoltage(new CpuTuningProbe("Intel", "CpuTuneProbeFailed", ex.Message, []), changed: false);
        }
        finally
        {
            IntelVoltagePanel.IsEnabled = true;
            IntelVoltageRefreshButton.IsEnabled = true;
            _intelVoltageBusy = false;
        }
    }

    private void SaveIntelVoltageSnapshot()
    {
        if (_intelVoltageBusy || _intelXtuBlocked)
        {
            return;
        }
        var offsets = new Dictionary<string, int>();
        foreach (IntelVoltageRow row in _intelRows.Where(row => row.CanWrite && row.Edited))
        {
            if (!row.TryGetOffset(out int mv))
            {
                ShowLiveStatus(WpfStrings.L("请输入项目范围内的整数。", "Enter an integer within the control range."));
                return;
            }
            offsets.Add(row.Id, mv);
        }
        if (offsets.Count == 0)
        {
            return;
        }
        if (_intelPreviewOffsets != null)
        {
            foreach (var (id, offset) in offsets)
            {
                _intelPreviewSaved[id] = offset;
            }
        }
        else if (!CpuTuningService.SaveIntelVoltage(offsets))
        {
            ShowLiveStatus(WpfStrings.L("调节配置保存失败。", "Failed to save tuning settings."));
            return;
        }
        UpdateIntelSettingsControls(IntelSavedOffsets);
        foreach (IntelVoltageRow row in _intelRows) row.Edited = false;
        ShowLiveStatus(_intelPreviewOffsets != null
            ? WpfStrings.L("已保存修改项（预览）。", "Edited settings saved (preview).")
            : WpfStrings.L("已保存修改项。", "Edited settings saved."));
    }

    private void SetIntelVoltageAutoApply()
    {
        bool enabled = AutoApplyCheck.IsChecked == true;
        if (enabled && _intelPreviewOffsets == null && Confirm(WpfStrings.L(
                "开启后，MRT 将在启动时应用已保存的 Intel 调节参数。请确认设置稳定。是否继续？",
                "MRT will apply saved Intel tuning settings at startup. Confirm that these settings are stable before continuing."),
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            AutoApplyCheck.IsChecked = false;
            return;
        }
        if (_intelPreviewOffsets != null)
        {
            _intelPreviewAutoApply = enabled;
        }
        else if (!CpuTuningService.SetIntelVoltageAutoApply(enabled))
        {
            ShowLiveStatus(WpfStrings.L("开机自动应用设置保存失败。", "Failed to save the startup auto-apply setting."));
            return;
        }
        UpdateIntelSettingsControls(IntelSavedOffsets);
        if (!_intelXtuBlocked)
        {
            ShowLiveStatus(enabled
                ? WpfStrings.L("已开启开机自动应用。", "Startup auto-apply enabled.")
                : WpfStrings.L("已关闭开机自动应用。", "Startup auto-apply disabled."));
        }
    }

    private void UpdateIntelSettingsControls(IReadOnlyDictionary<string, int> saved)
    {
        bool canApplySaved = !_intelXtuBlocked && saved.Count > 0
            && saved.Keys.All(id => _intelRows.Any(row => row.Id == id && row.CanWrite));
        SaveSnapshotButton.IsEnabled = !_intelXtuBlocked && _intelRows.Any(row => row.CanWrite);
        LoadSnapshotButton.IsEnabled = canApplySaved;
        AutoApplyCheck.IsChecked = _intelPreviewOffsets != null ? _intelPreviewAutoApply : CpuTuningService.IntelVoltageAutoApplyEnabled;
        AutoApplyCheck.IsEnabled = !_intelXtuBlocked && (canApplySaved || AutoApplyCheck.IsChecked == true);
        ResetButton.IsEnabled = !_intelXtuBlocked && (_intelHasChanges || saved.Count > 0);
    }

    private void RenderIntelPreview(string? appliedId = null)
    {
        decimal[] offsets = _intelPreviewOffsets!;
        CpuTuningOption[] options = IntelVoltageFields.Select((option, index) => option with
        {
            Current = option.Id == "intel-vr-current" ? null : offsets[index],
            CanWrite = option.Id != "intel-vr-current"
        }).ToArray();
        RenderIntelVoltage(new CpuTuningProbe("Intel® Core™ i9-14900HX", "CpuTuneIntelReady", string.Empty, options),
            !offsets.SequenceEqual(PreviewOriginalOffsets), appliedId);
    }

    private static bool IsIntelXtuBlocked(string statusKey) =>
        statusKey is "CpuTuneIntelInUse" or "CpuTuneIntelXtuUnknown" or "CpuTuneThrottleStopInUse";

    private void RenderIntelVoltage(CpuTuningProbe probe, bool changed, string? appliedId = null, bool useCurrent = false)
    {
        RefreshCpuConflictState();
        _intelXtuBlocked = !CpuPage.IsEnabled || IsIntelXtuBlocked(probe.StatusKey);
        _intelHasChanges = changed;
        var saved = IntelSavedOffsets;
        CpuText.Text = probe.Cpu;
        CpuText.ToolTip = string.IsNullOrEmpty(probe.Detail) ? null : probe.Detail;
        var drafts = !useCurrent ? _intelRows.Where(row => row.Edited && row.Id != appliedId)
            .ToDictionary(row => row.Id, row => row.Entry) : new Dictionary<string, string>();
        _intelRows = IntelVoltageFields.Select(field =>
        {
            var option = _intelXtuBlocked ? field : probe.Options.FirstOrDefault(option => option.Id == field.Id) ?? field;
            var voltageRow = new IntelVoltageRow(option);
            if (voltageRow.CanWrite)
            {
                if (drafts.TryGetValue(voltageRow.Id, out string? draft))
                {
                    voltageRow.Entry = draft;
                }
                else if (!useCurrent && saved.TryGetValue(field.Id, out int offset))
                {
                    voltageRow.Entry = offset.ToString(CultureInfo.CurrentCulture);
                    voltageRow.Edited = false;
                }
            }
            return voltageRow;
        }).ToArray();
        IntelVoltageRows.ItemsSource = _intelRows.Where(row => row.Unit == "mV");
        IntelClockRows.ItemsSource = _intelRows.Where(row => row.Unit == "×");
        IntelVoltageRow[] currentRows = _intelRows.Where(row => row.Unit == "A" && row.CanWrite).ToArray();
        IntelCurrentRows.ItemsSource = currentRows;
        IntelCurrentPanel.Visibility = currentRows.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        IntelCurrentHint.Text = WpfStrings.L("此平台使用旧式 VR 电流限制，单位为安培。", "This platform uses the legacy VR current limit in amperes.");
        IntelVoltageRows.Margin = _intelRows.Length > 0
            ? new Thickness(0, 0, 0, -8)
            : new Thickness(0);
        UpdateIntelSettingsControls(saved);
        string summary = probe.StatusKey switch
        {
            "CpuTuneIntelReady" => "",
            "CpuTuneIntelPartial" => "",
            "CpuTuneDriverMissing" => WpfStrings.L("需要 PawnIO 驱动。安装后点击刷新。", "PawnIO is required. Select Refresh after installing it."),
            "CpuTuneAdminRequired" => WpfStrings.L("需要以管理员身份运行。", "Run MROToolkit as administrator."),
            "CpuTuneIntelInUse" => WpfStrings.L("XTU 正在运行，Intel 调节不可用。", "XTU is running. Intel tuning is unavailable."),
            "CpuTuneThrottleStopInUse" => WpfStrings.L("请确认 ThrottleStop 已完全退出。", "Make sure ThrottleStop has exited."),
            "CpuTuneIntelXtuUnknown" => WpfStrings.L("无法确认 XTU 运行状态，MRT 电压调节暂不可用。", "MRT voltage tuning is unavailable because the XTU status could not be verified."),
            "CpuTuneUnsupported" => WpfStrings.L("当前处理器或固件限制了参数调节。", "Tuning is restricted by this processor or its firmware."),
            _ => WpfStrings.L("读取调节参数失败。", "Failed to read tuning settings.")
        };
        if (summary.Length == 0)
        {
            ClearTransientStatus(StatusText);
        }
        else
        {
            ShowLiveStatus(summary, probe.Detail);
        }
    }

    private sealed class IntelVoltageRow : INotifyPropertyChanged
    {
        private readonly CpuTuningOption _option;
        private string _entry;
        private int _sliderValue;

        public IntelVoltageRow(CpuTuningOption option)
        {
            _option = option;
            _sliderValue = (int)Math.Clamp(decimal.Round(option.Current ?? option.Maximum), Minimum, Maximum);
            _entry = option.Current.HasValue ? _sliderValue.ToString(CultureInfo.CurrentCulture) : string.Empty;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        public string Id => _option.Id;
        public string Name => Id switch
        {
            "intel-p-ratio" => WpfStrings.L("P 核睿频上限", "P-core turbo limit"),
            "intel-e-ratio" => WpfStrings.L("E 核睿频上限", "E-core turbo limit"),
            "intel-ring-ratio" => WpfStrings.L("Ring / 缓存倍频上限", "Ring / cache ratio limit"),
            "intel-vr-current" => WpfStrings.L("VR 电流上限", "VR current limit"),
            _ => Localized(_option.LabelKey)
        };
        public string Unit => _option.Unit;
        public bool Edited { get; set; }
        public bool CanWrite => _option.CanWrite;
        public decimal Minimum => _option.Minimum;
        public decimal Maximum => _option.Maximum;
        public string MinimumLabel => Minimum + " " + Unit;
        public string MaximumLabel => Maximum + " " + Unit;
        public string CurrentLabel => WpfStrings.L("当前 ", "Current ") +
            (_option.Current is decimal offset
                ? offset.ToString("0.##", CultureInfo.CurrentCulture) + " " + Unit
                    + (CanWrite ? "" : WpfStrings.L(" · 只读", " · Read only"))
                : WpfStrings.L("此平台不可用", "Unavailable"));
        public bool CanApply => CanWrite && TryParseEntry(_entry, out int offset)
            && (_option.Current is not decimal current || offset != decimal.Round(current));

        public int SliderValue
        {
            get => _sliderValue;
            set => Entry = value.ToString(CultureInfo.CurrentCulture);
        }

        public string Entry
        {
            get => _entry;
            set
            {
                if (value == _entry)
                {
                    return;
                }
                _entry = value;
                Edited = true;
                if (TryParseEntry(value, out int offset) && offset != _sliderValue)
                {
                    _sliderValue = offset;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SliderValue)));
                }
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Entry)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanApply)));
            }
        }

        public bool TryGetOffset(out int value) => TryParseEntry(_entry, out value);

        private bool TryParseEntry(string text, out int value) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out value)
            && value >= Minimum && value <= Maximum;
    }
}
