using Application;
using Application.Configuration;
using Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ConsoleUI;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Configuration
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false)
            .AddUserSecrets<TelegramOptions>(optional: true)
            .AddEnvironmentVariables();

        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);

        // Console-specific
        builder.Services.AddSingleton<IConsolePrompt, ConsolePrompt>();
        builder.Services.AddHostedService<ConsoleUi>();

        using var host = builder.Build();

        var wtLogger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("WTelegram");
        WTelegram.Helpers.Log = (level, message) => wtLogger.Log((LogLevel)level, "{Message}", message);

        await host.RunAsync();
        return 0;
    }
}
