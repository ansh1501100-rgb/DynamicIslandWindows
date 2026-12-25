using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace DynamicIsland.App.Logging;

/// <summary>
/// Structured rolling file logger writing diagnostics to %LocalAppData%\DynamicIslandWindows\logs\app.log.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly string _logFilePath;
    private readonly object _writeGate = new();
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new(StringComparer.Ordinal);

    public FileLoggerProvider(string? logDirectory = null)
    {
        var dir = logDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DynamicIslandWindows",
            "logs");
        Directory.CreateDirectory(dir);
        _logFilePath = Path.Combine(dir, "app.log");
    }

    public ILogger CreateLogger(string categoryName)
        => _loggers.GetOrAdd(categoryName, name => new FileLogger(name, _logFilePath, _writeGate));

    public void Dispose()
    {
        _loggers.Clear();
    }

    private sealed class FileLogger(string category, string path, object gate) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var message = formatter(state, exception);
            var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{logLevel}] {category}: {message}";
            if (exception is not null)
            {
                line += Environment.NewLine + exception;
            }

            System.Diagnostics.Debug.WriteLine(line);

            lock (gate)
            {
                try
                {
                    if (File.Exists(path) && new FileInfo(path).Length > 2 * 1024 * 1024)
                    {
                        File.Move(path, path + ".1", overwrite: true);
                    }
                    File.AppendAllText(path, line + Environment.NewLine);
                }
                catch
                {
                    // Never crash application due to log file lock.
                }
            }
        }
    }
}
