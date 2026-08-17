namespace MeowSSH.Core.Models;

/// <summary>
/// Portable, secret-free collection of SSH connection profiles.
/// </summary>
public sealed record ProfileBundle
{
    public const string FormatIdentifier = "meowssh.profile-bundle";

    public const int CurrentVersion = 1;

    public required string Format { get; init; }

    public required int Version { get; init; }

    public required DateTimeOffset ExportedAtUtc { get; init; }

    public required List<ProfileBundleEntry> Profiles { get; init; }
}

/// <summary>
/// Secret-free profile representation used by <see cref="ProfileBundle"/>.
/// It intentionally has no profile identifier or credential reference.
/// </summary>
public sealed record ProfileBundleEntry
{
    public required string Name { get; init; }

    public required string Host { get; init; }

    public int Port { get; init; } = 22;

    public required string Username { get; init; }

    public required AuthenticationMethod AuthenticationMethod { get; init; }

    /// <summary>
    /// Local path metadata only. The referenced private key, its contents, and its
    /// passphrase are never copied into a profile bundle. The path itself may reveal
    /// local filesystem information and should be reviewed before sharing a bundle.
    /// </summary>
    public string? PrivateKeyPath { get; init; }

    public string? Description { get; init; }

    public List<string> Tags { get; init; } = new();

    public string TerminalType { get; init; } = "xterm-256color";

    public string EncodingName { get; init; } = "utf-8";

    public string? StartupCommand { get; init; }

    public int ConnectTimeoutSeconds { get; init; } = 15;

    public int KeepAliveSeconds { get; init; } = 30;

    public bool AutoReconnect { get; init; }

    public bool IsFavorite { get; init; }
}

public sealed record ProfileBundleImportResult
{
    public required int ImportedCount { get; init; }

    public required int SkippedCount { get; init; }

    public required IReadOnlyList<Guid> ImportedProfileIds { get; init; }
}
