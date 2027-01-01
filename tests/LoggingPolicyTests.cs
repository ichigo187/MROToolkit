using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MROToolkit.Tests;

public sealed class LoggingPolicyTests
{
    [Fact]
    public void SuccessfulBootMilestonesStayOutOfErrorLog()
    {
        string marker = Guid.NewGuid().ToString();
        MROToolkit.Hardware.BootTrace.Mark(marker);

        Assert.DoesNotContain(marker, Logger.SnapshotErrorBuffer());
        Assert.Contains("[INFO] [boot-trace] " + marker, Logger.SnapshotRingBuffer());
    }

    [Theory]
    [InlineData("[ec-write] 0x783 ← 0x2D", Logger.LogSeverity.Info)]
    [InlineData("[ec-write] 0x783 ← 0x2D（写入失败）", Logger.LogSeverity.Error)]
    [InlineData("[light-restore] 键盘灯按保存设置重放成功", Logger.LogSeverity.Info)]
    [InlineData("[light-restore] 键盘灯按保存设置重放失败（不重试）", Logger.LogSeverity.Error)]
    [InlineData("[tongfang-ec] EC 模式切换 ⇒ OK", Logger.LogSeverity.Info)]
    [InlineData("[tongfang-ec] EC 模式切换 ⇒ FAIL", Logger.LogSeverity.Error)]
    public void OperationResultsKeepFailuresAtErrorLevel(string message, Logger.LogSeverity expected)
    {
        Assert.Equal(expected, Logger.ClassifySeverity(message));
    }

    [Fact]
    public void FrequentSamplesAreBoundedAcrossTwoMinutes()
    {
        string key = Guid.NewGuid().ToString();
        int accepted = 0;
        for (long now = 0; now < 120000; now += 125)
            if (Logger.TryAcquireInterval(key, now, Logger.TelemetryLogIntervalMs)) accepted++;

        Assert.Equal(4, accepted);
        Assert.True(Logger.TryAcquireInterval(key + "other", 125, Logger.TelemetryLogIntervalMs));
    }

    [Fact]
    public void ConcurrentSamplesShareOneInterval()
    {
        string key = Guid.NewGuid().ToString();
        int accepted = 0;
        Parallel.For(0, 100, _ =>
        {
            if (Logger.TryAcquireInterval(key, 1000, Logger.TelemetryLogIntervalMs))
                Interlocked.Increment(ref accepted);
        });

        Assert.Equal(1, accepted);
    }

    [Fact]
    public void ChangingValuesAreThrottledBeforeEnteringMemoryLog()
    {
        string marker = Guid.NewGuid().ToString();
        for (int value = 0; value < 100; value++)
            Logger.WriteTelemetry(marker, marker + " value=" + value);

        Assert.Single(Logger.SnapshotRingBuffer().Split(Environment.NewLine), line => line.Contains(marker));
        string errorMarker = Guid.NewGuid().ToString();
        Logger.WriteError(errorMarker);
        Assert.Contains(errorMarker, Logger.SnapshotErrorBuffer());
    }

    [Fact]
    public void CleanupKeepsRecentGenerationsAndRemovesOnlyExpiredOrExcessLogs()
    {
        string directory = Path.Combine(Path.GetTempPath(), "mrt-log-policy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            DateTime now = DateTime.UtcNow;
            foreach (string name in new[] { "log.txt", "log.1.txt", "log.2.txt", "log.3.txt", "log.4.txt", "log.0.txt", "logic.txt", "log.custom.txt" })
                File.WriteAllText(Path.Combine(directory, name), name);
            File.SetLastWriteTimeUtc(Path.Combine(directory, "log.1.txt"), now.AddDays(-15));
            File.SetLastWriteTimeUtc(Path.Combine(directory, "log.txt"), now.AddDays(-15));

            Logger.CleanupDirectory(directory, now);

            Assert.Equal(new[] { "log.2.txt", "log.3.txt", "log.custom.txt", "log.txt", "logic.txt" },
                Directory.GetFiles(directory).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void CleanupBoundsCrashFileAndKeepsNewestCompleteLines()
    {
        string directory = Path.Combine(Path.GetTempPath(), "mrt-crash-policy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "crash.txt");
            string oldLine = new string('x', 120) + Environment.NewLine;
            File.WriteAllText(path, string.Concat(Enumerable.Repeat(oldLine, 20000)) + "newest-record" + Environment.NewLine, new UTF8Encoding(false));

            Logger.CleanupDirectory(directory, DateTime.UtcNow);

            Assert.InRange(new FileInfo(path).Length, 1, 2 * 1024 * 1024);
            Assert.EndsWith("newest-record" + Environment.NewLine, File.ReadAllText(path));
            Assert.False(File.Exists(path + ".cleanup"));
        }
        finally { Directory.Delete(directory, true); }
    }
}
