using System;

/// <summary>由调用方串行使用，保留异常变化、周期汇总和恢复记录。</summary>
internal sealed class RepeatedFailureLog
{
    internal const int SummaryIntervalMs = 5 * 60 * 1000;
    private readonly string _source;
    private string _reason;
    private long _startedAt;
    private long _reportedAt;
    private int _failures;
    private int _suppressed;

    internal RepeatedFailureLog(string source) => _source = source;

    internal string Record(string reason, long now)
    {
        bool first = _failures == 0;
        bool changed = !first && _reason != reason;
        if (first) _startedAt = now;
        _failures++;
        if (!first && !changed && now - _reportedAt < SummaryIntervalMs)
        {
            _suppressed++;
            return null;
        }
        string message = $"{_source} {reason} · 连续失败={_failures} · 已合并重复={_suppressed} · 持续={Math.Max(0, now - _startedAt) / 1000}s";
        _reason = reason;
        _reportedAt = now;
        _suppressed = 0;
        return message;
    }

    internal string Recover(long now)
    {
        if (_failures == 0) return null;
        string message = $"{_source} 已恢复 · 此前失败={_failures} · 已合并重复={_suppressed} · 持续={Math.Max(0, now - _startedAt) / 1000}s";
        Reset();
        return message;
    }

    internal void Reset()
    {
        _reason = null;
        _failures = _suppressed = 0;
    }
}
