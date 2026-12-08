using System.Collections.Concurrent;
using Application.Configuration;
using Application.Sessions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Sessions;

public sealed class UserSessionStore : IUserSessionStore
{
    private readonly TelegramOptions _options;
    private readonly ILogger<UserSessionStore> _logger;
    private readonly ConcurrentDictionary<long, SemaphoreSlim> _fileLocks = new();

    public UserSessionStore(IOptions<TelegramOptions> options, ILogger<UserSessionStore> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task<bool> ExistsAsync(long userId, CancellationToken ct = default) =>
        Task.FromResult(File.Exists(GetSessionPath(userId)));

    public async Task<byte[]?> LoadAsync(long userId, CancellationToken ct = default)
    {
        var path = GetSessionPath(userId);
        var fileLock = _fileLocks.GetOrAdd(userId, static _ => new SemaphoreSlim(1, 1));
        await fileLock.WaitAsync(ct);
        try
        {
            if (!File.Exists(path))
            {
                _logger.LogInformation("No stored session for user {UserId}; fresh login required", userId);
                return null;
            }

            var bytes = await File.ReadAllBytesAsync(path, ct);
            _logger.LogInformation("Loaded local session for user {UserId} ({Bytes} bytes)", userId, bytes.Length);
            return bytes;
        }
        finally
        {
            fileLock.Release();
        }
    }

    public async Task SaveAsync(
        long userId,
        byte[] sessionBytes,
        string? phone,
        string? displayName,
        CancellationToken ct = default)
    {
        var path = GetSessionPath(userId);
        var directory = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException($"Session path '{path}' has no directory.");
        Directory.CreateDirectory(directory);

        var fileLock = _fileLocks.GetOrAdd(userId, static _ => new SemaphoreSlim(1, 1));
        await fileLock.WaitAsync(ct);
        var temporaryPath = path + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, sessionBytes, ct);
            File.Move(temporaryPath, path, overwrite: true);
            _logger.LogDebug("Saved local session for user {UserId} ({Bytes} bytes)", userId, sessionBytes.Length);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            fileLock.Release();
        }
    }

    public Task TouchAsync(long userId, CancellationToken ct = default) => Task.CompletedTask;

    public async Task DeleteAsync(long userId, CancellationToken ct = default)
    {
        var path = GetSessionPath(userId);
        var fileLock = _fileLocks.GetOrAdd(userId, static _ => new SemaphoreSlim(1, 1));
        await fileLock.WaitAsync(ct);
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        finally
        {
            fileLock.Release();
        }
    }

    private string GetSessionPath(long userId)
    {
        if (userId == 0) return _options.ResolvedSessionPathname;
        return Path.Combine(_options.ResolvedOutputDirectory, "sessions", $"{userId}.session");
    }
}
