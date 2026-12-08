using Application.Configuration;
using Application.Sessions;
using Domain.Downloads;
using Infrastructure.Downloads;
using Infrastructure.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Maui.Storage;
using WTelegram;

namespace WTelegram.AndroidApp;

public sealed class AndroidTelegramClient : IAsyncDisposable
{
    private const long LocalSessionId = 0;

    private ServiceProvider? _services;
    private TelegramOptions? _options;
    private IUserSessionStore? _sessionStore;
    private SessionPool? _sessionPool;
    private LoginCoordinator? _loginCoordinator;
    private TelegramService? _telegram;
    private MessageLinkResolver? _linkResolver;
    private Client? _client;

    public LoginSession? CurrentLogin { get; private set; }
    public Task<Client>? LoginTask { get; private set; }

    public async Task ConfigureAsync(int apiId, string apiHash)
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
            _services = null;
        }

        var options = new TelegramOptions
        {
            ApiId = apiId,
            ApiHash = apiHash,
            OutputDirectory = Path.Combine(FileSystem.AppDataDirectory, "Downloads"),
            SessionPathname = "telegram_session.dat",
            ManifestFileName = ".downloaded.json",
            MaxConcurrentDownloads = 1
        };
        _options = options;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IOptions<TelegramOptions>>(Options.Create(options));
        services.AddSingleton<IOptions<SessionOptions>>(Options.Create(new SessionOptions()));
        services.AddSingleton<IUserSessionStore, UserSessionStore>();
        services.AddSingleton<LoginCoordinator>();
        services.AddSingleton<SessionPool>();
        services.AddSingleton<DownloadManifest>();
        services.AddSingleton<TelegramService>();
        services.AddSingleton<MessageLinkResolver>();

        _services = services.BuildServiceProvider();
        _sessionStore = _services.GetRequiredService<IUserSessionStore>();
        _sessionPool = _services.GetRequiredService<SessionPool>();
        _loginCoordinator = _services.GetRequiredService<LoginCoordinator>();
        _telegram = _services.GetRequiredService<TelegramService>();
        _linkResolver = _services.GetRequiredService<MessageLinkResolver>();
        _client = null;
        CurrentLogin = null;
        LoginTask = null;
    }

    public Task<bool> HasSavedSessionAsync(CancellationToken cancellationToken = default) =>
        RequireSessionStore().ExistsAsync(LocalSessionId, cancellationToken);

    public async Task ConnectWithSavedSessionAsync(CancellationToken cancellationToken = default)
    {
        _client = await Task.Run(
            () => RequireSessionPool().AcquireAsync(LocalSessionId, cancellationToken),
            cancellationToken);
    }

    public Task<Client> BeginLogin(CancellationToken cancellationToken = default)
    {
        var login = new LoginSession(LocalSessionId);
        if (!RequireLoginCoordinator().TryRegister(LocalSessionId, login))
            throw new InvalidOperationException("A Telegram login is already in progress.");

        CurrentLogin = login;
        var loginTask = Task.Run(async () =>
        {
            var client = await RequireSessionPool().AcquireAsync(LocalSessionId, cancellationToken);
            _client = client;
            return client;
        }, CancellationToken.None);
        LoginTask = loginTask;
        return loginTask;
    }

    public void CancelLogin() => _loginCoordinator?.Cancel(LocalSessionId);

    public async Task<IReadOnlyList<TelegramService.ChatInfo>> ListChatsAsync(CancellationToken cancellationToken = default) =>
        await RequireTelegram().ListChatsAsync(RequireClient(), cancellationToken);

    public async Task<IReadOnlyList<MediaItem>> GetChatMediaAsync(
        TelegramService.ChatInfo chat,
        string? query = null,
        CancellationToken cancellationToken = default)
    {
        var (peer, chatId) = await RequireTelegram().ResolvePeerAsync(
            RequireClient(), chat.Id.ToString(), cancellationToken);
        return string.IsNullOrWhiteSpace(query)
            ? await RequireTelegram().GetMediaAsync(RequireClient(), peer, chatId, 50, new HashSet<MediaKind>(), cancellationToken)
            : await RequireTelegram().SearchMediaAsync(RequireClient(), peer, chatId, query, new HashSet<MediaKind>(), 50, cancellationToken);
    }

    public async Task<IReadOnlyList<MediaItem>> GetStoriesAsync(
        string peerInput,
        bool pinned,
        CancellationToken cancellationToken = default)
    {
        var (peer, peerId) = await RequireTelegram().ResolvePeerAsync(RequireClient(), peerInput, cancellationToken);
        return pinned
            ? await RequireTelegram().GetPinnedStoriesAsync(RequireClient(), peer, peerId, 50, new HashSet<MediaKind>(), cancellationToken)
            : await RequireTelegram().GetActiveStoriesAsync(RequireClient(), peer, peerId, new HashSet<MediaKind>(), cancellationToken);
    }

    public async Task<MediaItem> ResolveMessageLinkAsync(string link, CancellationToken cancellationToken = default)
    {
        var (_, chatId, message) = await RequireLinkResolver().ResolveAsync(RequireClient(), link, cancellationToken);
        return MediaItem.TryFrom(chatId, message)
            ?? throw new InvalidOperationException("That message does not contain downloadable media.");
    }

    public async Task<string> DownloadAsync(MediaItem item, CancellationToken cancellationToken = default)
    {
        var options = _options ?? throw new InvalidOperationException("Configure Telegram credentials before downloading.");
        Directory.CreateDirectory(options.ResolvedOutputDirectory);
        var fileName = Domain.Common.FileHelpers.SanitizeFileName(item.DisplayName);
        var path = Path.Combine(options.ResolvedOutputDirectory, fileName);
        if (File.Exists(path))
        {
            var stem = Path.GetFileNameWithoutExtension(path);
            var extension = Path.GetExtension(path);
            path = Path.Combine(options.ResolvedOutputDirectory, $"{stem}_{item.MsgId}{extension}");
        }

        await RequireTelegram().DownloadMediaAsync(RequireClient(), item, null, cancellationToken);
        if (!File.Exists(path))
            throw new IOException($"Telegram reported the download completed, but '{path}' was not created.");
        return path;
    }

    private Client RequireClient() => _client ?? throw new InvalidOperationException("Connect to Telegram before using this feature.");
    private IUserSessionStore RequireSessionStore() => _sessionStore ?? throw new InvalidOperationException("Configure Telegram credentials first.");
    private SessionPool RequireSessionPool() => _sessionPool ?? throw new InvalidOperationException("Configure Telegram credentials first.");
    private LoginCoordinator RequireLoginCoordinator() => _loginCoordinator ?? throw new InvalidOperationException("Configure Telegram credentials first.");
    private TelegramService RequireTelegram() => _telegram ?? throw new InvalidOperationException("Configure Telegram credentials first.");
    private MessageLinkResolver RequireLinkResolver() => _linkResolver ?? throw new InvalidOperationException("Configure Telegram credentials first.");

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
            _services = null;
        }
    }
}
