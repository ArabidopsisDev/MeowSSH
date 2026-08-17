namespace MeowSSH.Core.Models;

/// <summary>
/// Host key presented during an SSH handshake.
/// </summary>
public sealed record HostKeyInfo
{
    public string Host { get; init; } = string.Empty;

    public int Port { get; init; } = 22;

    public string KeyAlgorithm { get; init; } = string.Empty;

    public string PublicKeyBase64 { get; init; } = string.Empty;

    public string FingerprintSha256 { get; init; } = string.Empty;
}
