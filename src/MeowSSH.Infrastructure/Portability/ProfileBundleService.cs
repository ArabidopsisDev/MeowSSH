using System.Text.Json;
using System.Text.Json.Serialization;
using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;

namespace MeowSSH.Infrastructure.Portability;

public sealed class ProfileBundleService
{
    private const int MaxBundleBytes = 8 * 1024 * 1024;
    private const int MaxProfiles = 10_000;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        MaxDepth = 32,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
        },
    };

    private readonly IProfileStore _profileStore;
    private readonly TimeProvider _timeProvider;

    public ProfileBundleService(
        IProfileStore profileStore,
        TimeProvider? timeProvider = null)
    {
        _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Exports all profiles, or only the requested profile identifiers, to a
    /// versioned JSON stream. The destination stream remains open.
    /// </summary>
    public async Task ExportAsync(
        Stream destination,
        IReadOnlyCollection<Guid>? profileIds = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));
        }

        var selectedIds = profileIds is null
            ? null
            : new HashSet<Guid>(profileIds);
        var storedProfiles = await _profileStore.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var entries = storedProfiles
            .Where(profile => selectedIds is null || selectedIds.Contains(profile.Id))
            .Select(MapForExport)
            .Select((entry, index) => ValidateAndNormalize(entry, index))
            .ToList();

        if (entries.Count > MaxProfiles)
        {
            throw new ProfileBundleException(
                ProfileBundleErrorCode.BundleTooLarge,
                $"A profile bundle may contain at most {MaxProfiles:N0} profiles.");
        }

        var bundle = new ProfileBundle
        {
            Format = ProfileBundle.FormatIdentifier,
            Version = ProfileBundle.CurrentVersion,
            ExportedAtUtc = _timeProvider.GetUtcNow(),
            Profiles = entries,
        };

        await JsonSerializer.SerializeAsync(
                destination,
                bundle,
                SerializerOptions,
                cancellationToken)
            .ConfigureAwait(false);
        await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Imports a versioned JSON bundle. Every imported profile receives a new ID and
    /// a new empty credential reference; no credential is imported from the bundle.
    /// Duplicate identities are skipped. The source stream remains open.
    /// </summary>
    public async Task<ProfileBundleImportResult> ImportAsync(
        Stream source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("The source stream must be readable.", nameof(source));
        }

        var payload = await ReadLimitedAsync(source, cancellationToken).ConfigureAwait(false);
        ValidateEnvelope(payload);

        ProfileBundle bundle;
        try
        {
            bundle = JsonSerializer.Deserialize<ProfileBundle>(payload, SerializerOptions)
                ?? throw new JsonException("The bundle document is empty.");
        }
        catch (JsonException exception)
        {
            throw new ProfileBundleException(
                ProfileBundleErrorCode.InvalidFormat,
                "The profile bundle does not match the supported schema.",
                exception);
        }

        if (bundle.Profiles is null)
        {
            throw new ProfileBundleException(
                ProfileBundleErrorCode.InvalidFormat,
                "The profile bundle is missing its profiles collection.");
        }

        if (bundle.Profiles.Count > MaxProfiles)
        {
            throw new ProfileBundleException(
                ProfileBundleErrorCode.BundleTooLarge,
                $"A profile bundle may contain at most {MaxProfiles:N0} profiles.");
        }

        // Validate the entire bundle before writing anything to the profile store.
        var normalizedEntries = bundle.Profiles
            .Select((entry, index) => ValidateAndNormalize(entry, index))
            .ToArray();

        var existingProfiles = await _profileStore.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var identities = existingProfiles
            .Select(ProfileIdentity.FromProfile)
            .ToHashSet();
        var profilesToImport = new List<ConnectionProfile>(normalizedEntries.Length);
        var skippedCount = 0;

        foreach (var entry in normalizedEntries)
        {
            var identity = ProfileIdentity.FromEntry(entry);
            if (!identities.Add(identity))
            {
                skippedCount++;
                continue;
            }

            profilesToImport.Add(CreateImportedProfile(entry));
        }

        foreach (var profile in profilesToImport)
        {
            await _profileStore.SaveAsync(profile, cancellationToken).ConfigureAwait(false);
        }

        return new ProfileBundleImportResult
        {
            ImportedCount = profilesToImport.Count,
            SkippedCount = skippedCount,
            ImportedProfileIds = profilesToImport.Select(profile => profile.Id).ToArray(),
        };
    }

    private static ProfileBundleEntry MapForExport(ConnectionProfile profile) =>
        new()
        {
            Name = profile.Name,
            Host = profile.Host,
            Port = profile.Port,
            Username = profile.Username,
            AuthenticationMethod = profile.AuthenticationMethod,
            PrivateKeyPath = profile.PrivateKeyPath,
            Description = profile.Description,
            Tags = profile.Tags?.ToList() ?? new List<string>(),
            TerminalType = profile.TerminalType,
            EncodingName = profile.EncodingName,
            StartupCommand = profile.StartupCommand,
            ConnectTimeoutSeconds = profile.ConnectTimeoutSeconds,
            KeepAliveSeconds = profile.KeepAliveSeconds,
            AutoReconnect = profile.AutoReconnect,
            IsFavorite = profile.IsFavorite,
        };

    private ConnectionProfile CreateImportedProfile(ProfileBundleEntry entry)
    {
        var id = Guid.NewGuid();
        var now = _timeProvider.GetUtcNow();
        return new ConnectionProfile
        {
            Id = id,
            Name = entry.Name,
            Host = entry.Host,
            Port = entry.Port,
            Username = entry.Username,
            AuthenticationMethod = entry.AuthenticationMethod,
            CredentialKey = $"meowssh/profile/{id:N}",
            PrivateKeyPath = entry.PrivateKeyPath,
            Description = entry.Description,
            Tags = entry.Tags.ToList(),
            TerminalType = entry.TerminalType,
            EncodingName = entry.EncodingName,
            StartupCommand = entry.StartupCommand,
            ConnectTimeoutSeconds = entry.ConnectTimeoutSeconds,
            KeepAliveSeconds = entry.KeepAliveSeconds,
            AutoReconnect = entry.AutoReconnect,
            IsFavorite = entry.IsFavorite,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
    }

    private static ProfileBundleEntry ValidateAndNormalize(ProfileBundleEntry? entry, int index)
    {
        if (entry is null)
        {
            throw InvalidProfile(index, "profile", "must be an object");
        }

        var host = NormalizeHost(entry.Host);
        if (host.Length is 0 or > 253
            || host.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            || host.IndexOfAny(['/', '\\', '@', '#', '?']) >= 0)
        {
            throw InvalidProfile(index, "host", "must be a valid hostname or IP address");
        }

        var username = entry.Username?.Trim() ?? string.Empty;
        if (username.Length is 0 or > 256
            || username.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
        {
            throw InvalidProfile(index, "username", "must be non-empty and contain no whitespace");
        }

        if (entry.Port is < 1 or > 65_535)
        {
            throw InvalidProfile(index, "port", "must be between 1 and 65535");
        }

        if (!Enum.IsDefined(entry.AuthenticationMethod))
        {
            throw InvalidProfile(index, "authenticationMethod", "is not supported");
        }

        var privateKeyPath = NormalizeOptional(entry.PrivateKeyPath);
        if (entry.AuthenticationMethod == AuthenticationMethod.PrivateKey
            && string.IsNullOrWhiteSpace(privateKeyPath))
        {
            throw InvalidProfile(index, "privateKeyPath", "is required for private-key authentication");
        }

        if (privateKeyPath?.Length > 4_096
            || privateKeyPath?.Any(char.IsControl) == true)
        {
            throw InvalidProfile(index, "privateKeyPath", "contains invalid path metadata");
        }

        if (entry.ConnectTimeoutSeconds is < 1 or > 300)
        {
            throw InvalidProfile(index, "connectTimeoutSeconds", "must be between 1 and 300");
        }

        if (entry.KeepAliveSeconds is < 0 or > 3_600)
        {
            throw InvalidProfile(index, "keepAliveSeconds", "must be between 0 and 3600");
        }

        var name = entry.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            name = $"{username}@{host}";
        }

        if (name.Length > 256)
        {
            throw InvalidProfile(index, "name", "must not exceed 256 characters");
        }

        var tags = (entry.Tags ?? new List<string>())
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim())
            .Where(tag => tag.Length <= 64 && !tag.Any(char.IsControl))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(64)
            .ToList();

        return entry with
        {
            Name = name,
            Host = host,
            Username = username,
            PrivateKeyPath = privateKeyPath,
            Description = NormalizeOptional(entry.Description),
            Tags = tags,
            TerminalType = string.IsNullOrWhiteSpace(entry.TerminalType)
                ? "xterm-256color"
                : entry.TerminalType.Trim(),
            EncodingName = string.IsNullOrWhiteSpace(entry.EncodingName)
                ? "utf-8"
                : entry.EncodingName.Trim(),
            StartupCommand = NormalizeOptional(entry.StartupCommand),
        };
    }

    private static string NormalizeHost(string? value)
    {
        var host = value?.Trim() ?? string.Empty;
        if (host.Length >= 2 && host[0] == '[' && host[^1] == ']')
        {
            host = host[1..^1];
        }

        return host.TrimEnd('.');
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ProfileBundleException InvalidProfile(
        int index,
        string field,
        string reason) =>
        new(
            ProfileBundleErrorCode.InvalidProfile,
            $"Profile at index {index} has an invalid {field}: it {reason}.");

    private static void ValidateEnvelope(ReadOnlyMemory<byte> payload)
    {
        try
        {
            using var document = JsonDocument.Parse(
                payload,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 32,
                });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out var formatElement)
                || formatElement.ValueKind != JsonValueKind.String
                || !string.Equals(
                    formatElement.GetString(),
                    ProfileBundle.FormatIdentifier,
                    StringComparison.Ordinal))
            {
                throw new ProfileBundleException(
                    ProfileBundleErrorCode.InvalidFormat,
                    "The file is not a MeowSSH profile bundle.");
            }

            if (!root.TryGetProperty("version", out var versionElement)
                || !versionElement.TryGetInt32(out var version))
            {
                throw new ProfileBundleException(
                    ProfileBundleErrorCode.InvalidFormat,
                    "The profile bundle has no valid version number.");
            }

            if (version != ProfileBundle.CurrentVersion)
            {
                throw new ProfileBundleException(
                    ProfileBundleErrorCode.UnsupportedVersion,
                    $"Profile bundle version {version} is not supported; this build supports version {ProfileBundle.CurrentVersion}.");
            }
        }
        catch (ProfileBundleException)
        {
            throw;
        }
        catch (JsonException exception)
        {
            throw new ProfileBundleException(
                ProfileBundleErrorCode.InvalidFormat,
                "The profile bundle is not valid JSON.",
                exception);
        }
    }

    private static async Task<byte[]> ReadLimitedAsync(
        Stream source,
        CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var block = new byte[64 * 1024];
        while (true)
        {
            var read = await source.ReadAsync(block.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > MaxBundleBytes)
            {
                throw new ProfileBundleException(
                    ProfileBundleErrorCode.BundleTooLarge,
                    $"The profile bundle exceeds the {MaxBundleBytes / (1024 * 1024)} MiB size limit.");
            }

            await buffer.WriteAsync(block.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    private readonly record struct ProfileIdentity(
        string Host,
        int Port,
        string Username,
        AuthenticationMethod AuthenticationMethod)
    {
        public static ProfileIdentity FromProfile(ConnectionProfile profile) =>
            new(
                NormalizeHost(profile.Host).ToUpperInvariant(),
                profile.Port,
                profile.Username.Trim(),
                profile.AuthenticationMethod);

        public static ProfileIdentity FromEntry(ProfileBundleEntry entry) =>
            new(
                NormalizeHost(entry.Host).ToUpperInvariant(),
                entry.Port,
                entry.Username.Trim(),
                entry.AuthenticationMethod);
    }
}
