using System;
using System.Threading;

namespace PawnIO;

/// <summary>在同一线程内串行执行完整的 MSR 读取、修改、写入和回读事务。</summary>
internal static class IntelMsrAccess
{
    private static readonly Mutex Gate = new(false, "Global\\Access_MSR");

    internal static IDisposable Enter() => TryEnter()
        ?? throw new TimeoutException("Intel MSR interface is busy.");

    internal static IDisposable? TryEnter(int timeoutMilliseconds = 1500)
    {
        bool acquired;
        try { acquired = Gate.WaitOne(timeoutMilliseconds); }
        catch (AbandonedMutexException) { acquired = true; }
        return acquired ? new Transaction() : null;
    }

    private sealed class Transaction : IDisposable
    {
        private bool _released;

        public void Dispose()
        {
            if (_released) return;
            Gate.ReleaseMutex();
            _released = true;
        }
    }
}
