using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;

namespace MeowSSH.Infrastructure.Persistence;

public sealed class JsonProfileStore : JsonFileStore<JsonProfileStore.ProfileDocument>, IProfileStore
{
    public JsonProfileStore(AppPaths paths)
        : base(paths.ProfilesFile)
    {
    }

    public Task<IReadOnlyList<ConnectionProfile>> GetAllAsync(
        CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<ConnectionProfile>>(
            document => document.Profiles
                .OrderByDescending(profile => profile.UpdatedAtUtc)
                .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray(),
            cancellationToken);

    public Task<ConnectionProfile?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ReadAsync(
            document => document.Profiles.FirstOrDefault(profile => profile.Id == id),
            cancellationToken);

    public Task SaveAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken = default) =>
        UpdateAsync<object?>(document =>
        {
            var index = document.Profiles.FindIndex(item => item.Id == profile.Id);
            if (index >= 0)
            {
                document.Profiles[index] = profile;
            }
            else
            {
                document.Profiles.Add(profile);
            }

            return null;
        }, cancellationToken);

    public Task<bool> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        UpdateAsync(
            document => document.Profiles.RemoveAll(profile => profile.Id == id) > 0,
            cancellationToken);

    public sealed class ProfileDocument
    {
        public int Version { get; set; } = 1;

        public List<ConnectionProfile> Profiles { get; set; } = new();
    }
}
