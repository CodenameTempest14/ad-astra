using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace AdAstra.Infrastructure.Logging;

public static class LoggingSetup
{
    /// <summary>
    /// Routes <see cref="ILogger{T}"/> to a rolling JSON-lines file, one file per day, 14 days kept (D-025).
    /// Each line is one event; "@m" holds the readable message. Never log student code or personal data.
    /// </summary>
    public static IServiceCollection AddAdAstraLogging(this IServiceCollection services, string logFolder, LogEventLevel minimumLevel = LogEventLevel.Information)
    {
        var serilog = new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .WriteTo.File(new RenderedCompactJsonFormatter(), Path.Combine(logFolder, "adastra-.log"),
                rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14)
            .CreateLogger();
        // dispose: true -> disposing the service provider flushes and closes the file.
        return services.AddLogging(builder => builder.ClearProviders().AddSerilog(serilog, dispose: true));
    }
}
