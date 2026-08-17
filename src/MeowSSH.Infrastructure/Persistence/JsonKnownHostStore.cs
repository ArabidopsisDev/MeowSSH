using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;

namespace MeowSSH.Infrastructure.Persistence;

public sealed class JsonKnownHostStore : JsonFileStore<JsonKnownHostStore.KnownHostsDocument>, IKnownHostStore
{
    public JsonKnownHostStore(AppPaths paths)
        : base(paths.KnownHostsFile)
    {
    }

    public Task<IReadOnlyList<KnownHostRecord>> GetAllAsync(
        CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<KnownHostRecord>>(
            document => document.Hosts
                .OrderBy(host => host.Host, StringComparer.OrdinalIgnoreCase)
                .ThenBy(host => host.Port)
                .ToArray(),
            cancellationToken);

    public Task<KnownHostRecord?> GetAsync(
        string host,
        int port,
        string keyAlgorithm,
        CancellationToken cancellationToken = default) =>
        ReadAsync(
            document => document.Hosts.FirstOrDefault(item =>
                string.Equals(item.Host, NormalizeHost(host), StringComparison.OrdinalIgnoreCase)
                && item.Port == port
                && string.Equals(item.KeyAlgorithm, keyAlgorithm, StringComparison.Ordinal)),
            cancellationToken);

    public Task SaveAsync(
        KnownHostRecord record,
        CancellationToken cancellationToken = default) =>
        UpdateAsync<object?>(document =>
        {
            var normalized = record with { Host = NormalizeHost(record.Host) };
            var index = document.Hosts.FindIndex(item =>
                string.Equals(item.Host, normalized.Host, StringComparison.OrdinalIgnoreCase)
                && item.Port == normalized.Port
                && string.Equals(item.KeyAlgorithm, normalized.KeyAlgorithm, StringComparison.Ordinal));
            if (index >= 0)
            {
                document.Hosts[index] = normalized;
            }
            else
            {
                document.Hosts.Add(normalized);
            }

            return null;
        }, cancellationToken);

    public Task<bool> DeleteAsync(
        string host,
        int port,
        string keyAlgorithm,
        CancellationToken cancellationToken = default) =>
        UpdateAsync(
            document => document.Hosts.RemoveAll(item =>
                string.Equals(item.Host, NormalizeHost(host), StringComparison.OrdinalIgnoreCase)
                && item.Port == port
                && string.Equals(item.KeyAlgorithm, keyAlgorithm, StringComparison.Ordinal)) > 0,
            cancellationToken);

    private static string NormalizeHost(string host) => host.Trim().TrimEnd('.').ToLowerInvariant();

    public sealed class KnownHostsDocument
    {
        public int Version { get; set; } = 1;

        public List<KnownHostRecord> Hosts { get; set; } = new();
    }
}
