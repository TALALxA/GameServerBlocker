using Microsoft.Extensions.Logging;

namespace GameServerBlocker.Infrastructure.Logging;

/// <summary>
/// Individual category logger writing formatted lines to the FileLoggerProvider queue.
/// </summary>
public sealed class FileLogger : ILogger
{
    private readonly Action<string> _messageSink;

    public FileLogger(string categoryName, Action<string> messageSink)
    {
        _messageSink = messageSink;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;

        var message = formatter(state, exception);
        var levelStr = GetLevelString(logLevel);

        var formattedLine = $"[{levelStr}] {message}";

        if (exception != null)
        {
            formattedLine += Environment.NewLine + exception.Message;
        }

        _messageSink(formattedLine);
    }

    private static string GetLevelString(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO",
        LogLevel.Warning => "WARNING",
        LogLevel.Error => "ERROR",
        LogLevel.Critical => "CRITICAL",
        _ => "INFO"
    };
}
