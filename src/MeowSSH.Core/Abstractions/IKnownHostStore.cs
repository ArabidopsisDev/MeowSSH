using MeowSSH.Core.Models;

namespace MeowSSH.Core.Abstractions;

public interface IKnownHostStore
{
    Task<IReadOnlyList<KnownHostRecord>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<KnownHostRecord?> GetAsync(
        string host,
        int port,
        string keyAlgorithm,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        KnownHostRecord record,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        string host,
        int port,
        string keyAlgorithm,
        CancellationToken cancellationToken = default);
}
