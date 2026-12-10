using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Enrichers.Span;
using Serilog.Events;

namespace Foundation.Dotnet.Hosting.Logging;

public static class SerilogBootstrapper
{
    public static IHostBuilder UseSerilog(this IHostBuilder host, string appName)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(appName);

        return host.UseSerilog((context, services, log) =>
        {
            var loggingOptions = GetLoggingOptions(context.Configuration);
            var logFilePath = LogPathResolver.ResolveLogFilePath(
                context.HostingEnvironment,
                loggingOptions,
                appName);

            log.ReadFrom.Configuration(context.Configuration)
               .ReadFrom.Services(services)
               .Enrich.FromLogContext()
               .Enrich.WithProperty("App", appName)
               .Enrich.WithSpan()
               .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
               .MinimumLevel.Override("System", LogEventLevel.Warning)
               .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
               .MinimumLevel.Override("Polly", LogEventLevel.Warning)
               .WriteTo.Console(
                   outputTemplate: "{Timestamp:HH:mm:ss} {Level:u3} {SourceContext} => {Message:lj}{NewLine}{Exception}")
               .WriteTo.File(
                   path: logFilePath,
                   rollingInterval: RollingInterval.Day,
                   retainedFileCountLimit: loggingOptions.RetainedFileCountLimit,
                   flushToDiskInterval: TimeSpan.FromSeconds(1),
                   restrictedToMinimumLevel: LogEventLevel.Information);
        });
    }

    private static FoundationLoggingOptions GetLoggingOptions(IConfiguration configuration)
    {
        var options = new FoundationLoggingOptions();
        configuration.GetSection(FoundationLoggingOptions.SectionName).Bind(options);

        if (string.IsNullOrWhiteSpace(options.Path))
        {
            options.Path = "artifacts/logs";
        }

        if (options.RetainedFileCountLimit <= 0)
        {
            options.RetainedFileCountLimit = 14;
        }

        return options;
    }
}
