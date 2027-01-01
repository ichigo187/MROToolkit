using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MROToolkit.Monitoring;

public sealed record FrameRateSnapshot(double? Fps, double? LowFps, double? FrameTimeMs, string Target, string Status)
{
    public double? DisplayFps { get; init; }
    public string DisplayStatus { get; init; } = "显示帧数据暂不可用";
}

/// <summary>按目标进程和交换链分别统计应用帧与显示帧，历史最多保留十秒。</summary>
internal sealed class FrameRateStatistics
{
    private sealed class Chain
    {
        internal readonly Queue<(double Time, double Ms)> Frames = new();
        internal readonly Queue<(double Time, double Ms)> Displayed = new();
        internal double Previous = double.NaN;
        internal double LastDisplayTime = double.NaN;
        internal long ReceivedAt;
        internal long AppReceivedAt;
        internal long DisplayReceivedAt;
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, Chain> _chains = new();
    private Dictionary<string, int> _columns = new(StringComparer.OrdinalIgnoreCase);
    private int _pid;
    private string _target = "";

    internal void SetTarget(int pid, string target)
    {
        lock (_gate)
        {
            if (_pid == pid) return;
            _pid = pid;
            _target = target;
            _chains.Clear();
        }
    }

    internal void Accept(string line, long now)
    {
        string[] fields = ParseCsv(line);
        lock (_gate)
        {
            if (fields.Length > 1 && fields.Any(value => value.Equals("ProcessID", StringComparison.OrdinalIgnoreCase)))
            {
                _columns = fields.Select((name, index) => (name, index))
                    .GroupBy(item => item.name, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(group => group.Key, group => group.First().index, StringComparer.OrdinalIgnoreCase);
                return;
            }
            string Field(string key) => _columns.TryGetValue(key, out int index) && index < fields.Length ? fields[index] : "";
            if (_pid <= 0 || !int.TryParse(Field("ProcessID"), out int pid)) return;
            string application = Field("Application");
            if (pid != _pid && !application.Equals(_target + ".exe", StringComparison.OrdinalIgnoreCase)) return;
            bool modern = _columns.ContainsKey("CPUStartTime");
            if (!double.TryParse(Field(modern ? "CPUStartTime" : "TimeInSeconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out double time)
                || !double.IsFinite(time) || time < 0) return;
            if (modern) time /= 1000;
            string key = pid.ToString(CultureInfo.InvariantCulture) + "/" + Field("SwapChainAddress");
            if (!_chains.TryGetValue(key, out Chain chain))
            {
                if (_chains.Count >= 16)
                    _chains.Remove(_chains.MinBy(pair => pair.Value.ReceivedAt).Key);
                _chains[key] = chain = new Chain();
            }
            string frameType = Field("FrameType");
            // 生成帧可能共用应用帧时间戳，显示统计须先于应用帧的去重。
            if (modern && !frameType.Equals("Repeated", StringComparison.OrdinalIgnoreCase)
                && double.TryParse(Field("DisplayedTime"), NumberStyles.Float, CultureInfo.InvariantCulture, out double displayedMs)
                && double.TryParse(Field("DisplayLatency"), NumberStyles.Float, CultureInfo.InvariantCulture, out double latency)
                && double.IsFinite(latency) && latency >= 0
                && double.IsFinite(displayedMs) && displayedMs > 0 && displayedMs <= 2500)
            {
                double displayTime = time + latency / 1000;
                if (!double.IsFinite(chain.LastDisplayTime) || displayTime > chain.LastDisplayTime)
                {
                    chain.LastDisplayTime = displayTime;
                    chain.DisplayReceivedAt = now;
                    AddSample(chain.Displayed, displayTime, displayedMs);
                }
            }
            chain.ReceivedAt = now;
            if (frameType.Length > 0 && !frameType.Equals("Application", StringComparison.OrdinalIgnoreCase)
                && !frameType.Equals("NotSet", StringComparison.OrdinalIgnoreCase)) return;
            double.TryParse(Field(modern ? "FrameTime" : "msBetweenPresents"), NumberStyles.Float, CultureInfo.InvariantCulture, out double ms);
            if (!modern && (!double.IsFinite(ms) || ms <= 0)) ms = (time - chain.Previous) * 1000;
            if (double.IsFinite(chain.Previous) && time <= chain.Previous) return;
            chain.Previous = time;
            if (!double.IsFinite(ms) || ms <= 0 || ms > 2500) return;
            chain.AppReceivedAt = now;
            AddSample(chain.Frames, time, ms);
        }
    }

    private static void AddSample(Queue<(double Time, double Ms)> samples, double time, double ms)
    {
        samples.Enqueue((time, ms));
        while (samples.Count > 8192 || samples.TryPeek(out var first) && time - first.Time > 10)
            samples.Dequeue();
    }

    internal FrameRateSnapshot Read(long now)
    {
        lock (_gate)
        {
            Chain active = _chains.Values.Where(chain => now - chain.ReceivedAt <= 2500 && (chain.Frames.Count > 0 || chain.Displayed.Count > 0))
                .OrderByDescending(chain => now - chain.AppReceivedAt <= 2500
                    ? chain.Frames.Count(frame => frame.Time >= chain.Previous - 1) : 0)
                .ThenByDescending(chain => chain.LastDisplayTime).FirstOrDefault();
            if (active == null) return new(null, null, null, _target, "等待前台程序提交帧");
            var displayed = active.Displayed.Where(frame => frame.Time >= active.LastDisplayTime - 1).ToArray();
            double? displayFps = now - active.DisplayReceivedAt <= 2500 && displayed.Length >= 4
                ? displayed.Length / (displayed[^1].Time - displayed[0].Time + displayed[^1].Ms / 1000) : null;
            var snapshot = new FrameRateSnapshot(null, null, null, _target, "正在收集帧数据")
            {
                DisplayFps = displayFps,
                DisplayStatus = displayFps.HasValue ? "显示 FPS · 包含采集器识别到的生成帧" : "显示帧数据暂不可用"
            };
            var recent = active.Frames.Where(frame => frame.Time >= active.Previous - 1).ToArray();
            if (now - active.AppReceivedAt > 2500 || recent.Length < 4) return snapshot;
            double[] times = recent.Select(frame => frame.Ms).Order().ToArray();
            double median = times.Length % 2 == 0 ? (times[times.Length / 2 - 1] + times[times.Length / 2]) / 2 : times[times.Length / 2];
            double? low = null;
            if (active.Frames.Count >= 100)
            {
                int count = Math.Max(1, (int)Math.Ceiling(active.Frames.Count * 0.01));
                low = 1000 / active.Frames.Select(frame => frame.Ms).OrderDescending().Take(count).Average();
            }
            return snapshot with { Fps = 1000 / recent.Average(frame => frame.Ms), LowFps = low, FrameTimeMs = median, Status = "应用 FPS" };
        }
    }

    internal static string[] ParseCsv(string line)
    {
        var fields = new List<string>();
        var field = new System.Text.StringBuilder();
        bool quoted = false;
        for (int index = 0; index < line.Length; index++)
        {
            char value = line[index];
            if (value == '"')
            {
                if (quoted && index + 1 < line.Length && line[index + 1] == '"') { field.Append(value); index++; }
                else quoted = !quoted;
            }
            else if (value == ',' && !quoted) { fields.Add(field.ToString().Trim()); field.Clear(); }
            else field.Append(value);
        }
        fields.Add(field.ToString().Trim());
        return fields.ToArray();
    }
}
