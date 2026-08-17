namespace MeowSSH.Core.Models;

/// <summary>
/// Describes a reusable SSH connection. Secret material is deliberately represented
/// only by <see cref="CredentialKey"/> and must be kept in an <c>ISecretStore</c>.
/// </summary>
public sealed record ConnectionProfile
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Name { get; init; } = string.Empty;

    public string Host { get; init; } = string.Empty;

    public int Port { get; init; } = 22;

    public string Username { get; init; } = string.Empty;

    public AuthenticationMethod AuthenticationMethod { get; init; } = AuthenticationMethod.Password;

    /// <summary>
    /// Opaque lookup key for a password or private-key passphrase. This is not a secret.
    /// </summary>
    public string? CredentialKey { get; init; }

    public string? PrivateKeyPath { get; init; }

    public Guid? FolderId { get; init; }

    public string? Description { get; init; }

    public List<string> Tags { get; init; } = new();

    public string TerminalType { get; init; } = "xterm-256color";

    public string EncodingName { get; init; } = "utf-8";

    public string? StartupCommand { get; init; }

    public int ConnectTimeoutSeconds { get; init; } = 15;

    public int KeepAliveSeconds { get; init; } = 30;

    public bool AutoReconnect { get; init; }

    public bool IsFavorite { get; init; }

    public DateTimeOffset? LastConnectedAtUtc { get; init; }

    public int ConnectionCount { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
