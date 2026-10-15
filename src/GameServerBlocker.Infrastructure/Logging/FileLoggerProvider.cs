using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;

namespace GameServerBlocker.Infrastructure.Logging;

/// <summary>
/// Thread-safe, lightweight file logger provider writing structured logs to disk.
/// Enforces a strict 3-day retention, 3-file maximum, and 5MB storage ceiling.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly string _logDirectory;
    private readonly BlockingCollection<string> _logQueue = new(new ConcurrentQueue<string>());
    private readonly Thread _workerThread;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();
    private string _currentDate = DateTimeOffset.Now.ToString("yyyy-MM-dd");
    private bool _disposed;

    public const int DefaultMaxRetentionDays = 3;
    public const int DefaultMaxLogFiles = 3;
    public const long DefaultMaxDirectorySizeBytes = 5 * 1024 * 1024; // 5 MB
    public const long DefaultMaxFileSizeBytes = 5 * 1024 * 1024;      // 5 MB

    public FileLoggerProvider(string? logDirectory = null)
    {
        _logDirectory = logDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameServerBlocker",
            "Logs");

        Directory.CreateDirectory(_logDirectory);
        CleanupOldLogs();

        _workerThread = new Thread(ProcessLogQueue)
        {
            IsBackground = true,
            Name = "GameServerBlocker-FileLogger"
        };
        _workerThread.Start();
    }

    /// <summary>
    /// Enforces log retention, max file count, and disk quota policies.
    /// Deletes logs older than maxRetentionDays, caps total files to maxFiles, and purges oldest logs if total size exceeds maxDirectorySizeBytes.
    /// </summary>
    public void CleanupOldLogs(
        int maxRetentionDays = DefaultMaxRetentionDays,
        int maxFiles = DefaultMaxLogFiles,
        long maxDirectorySizeBytes = DefaultMaxDirectorySizeBytes)
    {
        try
        {
            if (!Directory.Exists(_logDirectory))
                return;

            var dirInfo = new DirectoryInfo(_logDirectory);
            var logFiles = dirInfo.GetFiles("*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ToList();

            var cutoff = DateTimeOffset.Now.AddDays(-maxRetentionDays);
            var remainingFiles = new List<FileInfo>();

            // 1. Purge files older than retention days
            foreach (var file in logFiles)
            {
                if (file.LastWriteTimeUtc < cutoff.UtcDateTime)
                {
                    try { file.Delete(); } catch { }
                }
                else
                {
                    remainingFiles.Add(file);
                }
            }

            // 2. Enforce maximum log file count (keep newest maxFiles, delete older)
            if (remainingFiles.Count > maxFiles)
            {
                var filesToPurge = remainingFiles.Skip(maxFiles).ToList();
                foreach (var file in filesToPurge)
                {
                    try
                    {
                        file.Delete();
                        remainingFiles.Remove(file);
                    }
                    catch { }
                }
            }

            // 3. Enforce total directory size limit (purge oldest first)
            long totalSize = remainingFiles.Sum(f => f.Length);
            if (totalSize > maxDirectorySizeBytes)
            {
                var sortedOldestFirst = remainingFiles.OrderBy(f => f.LastWriteTimeUtc).ToList();
                foreach (var file in sortedOldestFirst)
                {
                    if (totalSize <= maxDirectorySizeBytes)
                        break;

                    try
                    {
                        var len = file.Length;
                        file.Delete();
                        totalSize -= len;
                    }
                    catch
                    {
                        // File may be locked by current process
                    }
                }
            }
        }
        catch
        {
            // Silently absorb cleanup errors to prevent application crashes
        }
    }

    public string LogDirectory => _logDirectory;

    public ILogger CreateLogger(string categoryName)
    {
        return _loggers.GetOrAdd(categoryName, name => new FileLogger(name, EnqueueMessage));
    }

    internal void EnqueueMessage(string message)
    {
        if (!_disposed && !_logQueue.IsAddingCompleted)
        {
            try
            {
                _logQueue.Add(message);
            }
            catch (InvalidOperationException)
            {
                // Queue was completed during shutdown
            }
        }
    }

    private void ProcessLogQueue()
    {
        while (!_logQueue.IsCompleted)
        {
            try
            {
                CheckDayRollover();

                if (_logQueue.TryTake(out var message, 1000, _cts.Token))
                {
                    WriteToFile(message);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Never crash logging thread
            }
        }

        // Drain any remaining messages on shutdown
        while (_logQueue.TryTake(out var message))
        {
            try
            {
                WriteToFile(message);
            }
            catch
            {
                // Ignore errors during final flush
            }
        }
    }

    internal void CheckDayRollover()
    {
        var today = DateTimeOffset.Now.ToString("yyyy-MM-dd");
        if (today != _currentDate)
        {
            _currentDate = today;
            CleanupOldLogs();
        }
    }

    private void WriteToFile(string message)
    {
        try
        {
            CheckDayRollover();

            var date = _currentDate;
            var filePath = Path.Combine(_logDirectory, $"gameserverblocker-{date}.log");

            var fileInfo = new FileInfo(filePath);
            if (fileInfo.Exists && fileInfo.Length >= DefaultMaxFileSizeBytes)
            {
                return;
            }

            File.AppendAllText(filePath, message + Environment.NewLine, Encoding.UTF8);
        }
        catch
        {
            // Silently absorb disk write errors to prevent application crashes
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _logQueue.CompleteAdding();
        _cts.Cancel();

        try
        {
            _workerThread.Join(500);
        }
        catch
        {
            // Ignore join timeouts
        }

        _cts.Dispose();
        _logQueue.Dispose();
        _loggers.Clear();
    }
}
