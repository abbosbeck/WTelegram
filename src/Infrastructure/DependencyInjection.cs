using Application.Configuration;
using Application.Sessions;
using Infrastructure.Downloads;
using Infrastructure.Sessions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<TelegramOptions>()
            .Bind(configuration.GetSection(TelegramOptions.SectionName));
        services.AddOptions<WebDownloaderOptions>()
            .Bind(configuration.GetSection(WebDownloaderOptions.SectionName));
        services.AddOptions<SessionOptions>()
            .Bind(configuration.GetSection(SessionOptions.SectionName));

        services.AddSingleton<IUserSessionStore, UserSessionStore>();
        services.AddSingleton<SessionPool>();
        services.AddHostedService<SessionPoolEvictionService>();

        services.AddSingleton<DownloadManifest>();
        services.AddSingleton<MessageLinkResolver>();
        services.AddSingleton<TelegramService>();
        services.AddSingleton<WebVideoDownloader>();

        return services;
    }
}
