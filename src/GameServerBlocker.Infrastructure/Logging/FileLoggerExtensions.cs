using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameServerBlocker.Infrastructure.Logging;

/// <summary>
/// Extension methods for registering file logging with Microsoft.Extensions.Logging.
/// </summary>
public static class FileLoggerExtensions
{
    public static ILoggingBuilder AddGameServerBlockerFileLogger(this ILoggingBuilder builder, string? logDirectory = null)
    {
        builder.Services.AddSingleton<ILoggerProvider>(_ => new FileLoggerProvider(logDirectory));
        return builder;
    }
}
