namespace MeowSSH.Core.Models;

public sealed record KnownHostRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Host { get; init; } = string.Empty;

    public int Port { get; init; } = 22;

    public string KeyAlgorithm { get; init; } = string.Empty;

    public string PublicKeyBase64 { get; init; } = string.Empty;

    public string FingerprintSha256 { get; init; } = string.Empty;

    public DateTimeOffset FirstSeenAtUtc { get; init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset LastSeenAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
