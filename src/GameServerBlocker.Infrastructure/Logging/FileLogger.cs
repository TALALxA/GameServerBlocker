using Microsoft.Extensions.Logging;

namespace GameServerBlocker.Infrastructure.Logging;

/// <summary>
/// Individual category logger writing formatted lines to the FileLoggerProvider queue.
/// </summary>
public sealed class FileLogger : ILogger
{
    private readonly string _categoryName;
    private readonly Action<string> _messageSink;

    public FileLogger(string categoryName, Action<string> messageSink)
    {
        _categoryName = GetShortCategoryName(categoryName);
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
        var timestamp = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz");
        var levelStr = GetLevelString(logLevel);

        var formattedLine = $"[{timestamp}] [{levelStr}] [{_categoryName}] {message}";

        if (exception != null)
        {
            formattedLine += Environment.NewLine + exception;
        }

        _messageSink(formattedLine);
    }

    private static string GetShortCategoryName(string categoryName)
    {
        if (string.IsNullOrWhiteSpace(categoryName))
        {
            return "General";
        }

        var lastDot = categoryName.LastIndexOf('.');
        if (lastDot >= 0 && lastDot < categoryName.Length - 1)
        {
            return categoryName.Substring(lastDot + 1);
        }

        return categoryName;
    }

    private static string GetLevelString(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "INF"
    };
}
