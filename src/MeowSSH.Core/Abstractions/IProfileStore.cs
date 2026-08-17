using MeowSSH.Core.Models;

namespace MeowSSH.Core.Abstractions;

public interface IProfileStore
{
    Task<IReadOnlyList<ConnectionProfile>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<ConnectionProfile?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
