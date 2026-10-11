using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;

namespace GameServerBlocker.Infrastructure.Logging;

/// <summary>
/// Thread-safe, lightweight file logger provider writing structured logs to disk.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly string _logDirectory;
    private readonly BlockingCollection<string> _logQueue = new(new ConcurrentQueue<string>());
    private readonly Thread _workerThread;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();
    private bool _disposed;

    public const int DefaultMaxRetentionDays = 7;
    public const long DefaultMaxDirectorySizeBytes = 10 * 1024 * 1024; // 10 MB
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
    /// Enforces log retention and disk quota policies.
    /// Deletes logs older than maxRetentionDays, and purges oldest logs if total size exceeds maxDirectorySizeBytes.
    /// </summary>
    public void CleanupOldLogs(int maxRetentionDays = DefaultMaxRetentionDays, long maxDirectorySizeBytes = DefaultMaxDirectorySizeBytes)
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

            // 2. Enforce total directory size limit (purge oldest first)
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
                if (_logQueue.TryTake(out var message, 200, _cts.Token))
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

    private void WriteToFile(string message)
    {
        try
        {
            var date = DateTimeOffset.Now.ToString("yyyy-MM-dd");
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
