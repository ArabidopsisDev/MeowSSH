using System.Collections.Concurrent;
using MeowSSH.Core.Abstractions;

namespace MeowSSH.Infrastructure.Security;

/// <summary>
/// Safe cross-platform fallback that keeps secrets only for the current process.
/// It deliberately reports persistence as unavailable so the UI never promises
/// that a password was stored between launches.
/// </summary>
public sealed class MemorySecretStore : ISecretStore
{
    private readonly ConcurrentDictionary<string, string> _secrets = new(StringComparer.Ordinal);

    public ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(false);

    public ValueTask<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_secrets.TryGetValue(key, out var secret) ? secret : null);
    }

    public ValueTask SetAsync(string key, string secret, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _secrets[key] = secret;
        return ValueTask.CompletedTask;
    }

    public ValueTask<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_secrets.TryRemove(key, out _));
    }
}
