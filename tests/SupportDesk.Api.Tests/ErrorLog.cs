using Microsoft.Extensions.Logging;

namespace SupportDesk.Api.Tests;

/// <summary>
/// Prints server-side errors to the test output. The API deliberately hides
/// them from callers, so without this a failing test only shows "500".
/// </summary>
public sealed class ErrorLog : ILoggerProvider, ILogger
{
    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
            Console.Error.WriteLine($"SERVER ERROR: {formatter(state, exception)} {exception?.GetBaseException().Message}");
    }

    public void Dispose()
    {
    }
}
