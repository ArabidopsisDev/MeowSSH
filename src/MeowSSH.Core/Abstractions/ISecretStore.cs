namespace MeowSSH.Core.Abstractions;

/// <summary>
/// Stores secrets in the current operating system's protected credential store.
/// Implementations must not silently fall back to plaintext persistence.
/// </summary>
public interface ISecretStore
{
    ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    ValueTask<string?> GetAsync(
        string key,
        CancellationToken cancellationToken = default);

    ValueTask SetAsync(
        string key,
        string secret,
        CancellationToken cancellationToken = default);

    ValueTask<bool> DeleteAsync(
        string key,
        CancellationToken cancellationToken = default);
}
