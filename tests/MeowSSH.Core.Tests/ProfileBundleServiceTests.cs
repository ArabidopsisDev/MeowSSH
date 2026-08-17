using System.Text;
using System.Text.Json;
using MeowSSH.Core.Models;
using MeowSSH.Infrastructure.Persistence;
using MeowSSH.Infrastructure.Portability;

namespace MeowSSH.Core.Tests;

public sealed class ProfileBundleServiceTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "MeowSSH.Tests",
        Guid.NewGuid().ToString("N"));

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        return Task.CompletedTask;
    }

    [Fact]
    public async Task ExportImport_RoundTripsMetadataWithFreshIdentityAndCredentialKey()
    {
        var sourceStore = CreateStore("source");
        var original = new ConnectionProfile
        {
            Id = Guid.NewGuid(),
            Name = "Production cat",
            Host = "prod.example.test",
            Port = 2222,
            Username = "meow",
            AuthenticationMethod = AuthenticationMethod.PrivateKey,
            CredentialKey = "credential:must-not-leave-this-device",
            PrivateKeyPath = "/home/meow/.ssh/id_ed25519",
            Description = "Imported metadata",
            Tags = new List<string> { "prod", "tokyo" },
            StartupCommand = "tmux attach || tmux new",
            IsFavorite = true,
        };
        await sourceStore.SaveAsync(original);

        await using var bundleStream = new MemoryStream();
        await new ProfileBundleService(sourceStore).ExportAsync(bundleStream);
        bundleStream.Position = 0;

        var destinationStore = CreateStore("destination");
        var result = await new ProfileBundleService(destinationStore).ImportAsync(bundleStream);
        var imported = Assert.Single(await destinationStore.GetAllAsync());

        Assert.Equal(1, result.ImportedCount);
        Assert.Equal(0, result.SkippedCount);
        Assert.Equal(imported.Id, Assert.Single(result.ImportedProfileIds));
        Assert.NotEqual(original.Id, imported.Id);
        Assert.NotEqual(original.CredentialKey, imported.CredentialKey);
        Assert.Equal($"meowssh/profile/{imported.Id:N}", imported.CredentialKey);
        Assert.Equal(original.Name, imported.Name);
        Assert.Equal(original.Host, imported.Host);
        Assert.Equal(original.Port, imported.Port);
        Assert.Equal(original.Username, imported.Username);
        Assert.Equal(original.AuthenticationMethod, imported.AuthenticationMethod);
        Assert.Equal(original.PrivateKeyPath, imported.PrivateKeyPath);
        Assert.Equal(original.Tags, imported.Tags);
        Assert.Equal(original.StartupCommand, imported.StartupCommand);
        Assert.True(imported.IsFavorite);
    }

    [Fact]
    public async Task Export_DoesNotContainIdsCredentialReferencesOrSecretFields()
    {
        var store = CreateStore("secret-check");
        await store.SaveAsync(new ConnectionProfile
        {
            Name = "Password host",
            Host = "host.example.test",
            Username = "cat",
            AuthenticationMethod = AuthenticationMethod.Password,
            CredentialKey = "credential:top-secret-reference",
        });

        await using var stream = new MemoryStream();
        await new ProfileBundleService(store).ExportAsync(stream);
        using var document = JsonDocument.Parse(stream.ToArray());
        var profile = Assert.Single(document.RootElement.GetProperty("profiles").EnumerateArray());
        var propertyNames = profile.EnumerateObject().Select(property => property.Name).ToArray();

        Assert.DoesNotContain(propertyNames, name =>
            name.Equals("id", StringComparison.OrdinalIgnoreCase)
            || name.Contains("credential", StringComparison.OrdinalIgnoreCase)
            || name.Equals("password", StringComparison.OrdinalIgnoreCase)
            || name.Equals("passphrase", StringComparison.OrdinalIgnoreCase)
            || name.Equals("secret", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            "credential:top-secret-reference",
            Encoding.UTF8.GetString(stream.ToArray()),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json", ProfileBundleErrorCode.InvalidFormat)]
    [InlineData("{\"format\":\"wrong\",\"version\":1,\"exportedAtUtc\":\"2026-01-01T00:00:00Z\",\"profiles\":[]}", ProfileBundleErrorCode.InvalidFormat)]
    [InlineData("{\"format\":\"meowssh.profile-bundle\",\"version\":2,\"exportedAtUtc\":\"2026-01-01T00:00:00Z\",\"profiles\":[]}", ProfileBundleErrorCode.UnsupportedVersion)]
    [InlineData("{\"format\":\"meowssh.profile-bundle\",\"version\":1,\"exportedAtUtc\":\"2026-01-01T00:00:00Z\"}", ProfileBundleErrorCode.InvalidFormat)]
    public async Task Import_RejectsMalformedAndUnsupportedBundles(
        string json,
        ProfileBundleErrorCode expectedError)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var service = new ProfileBundleService(CreateStore("invalid"));

        var exception = await Assert.ThrowsAsync<ProfileBundleException>(
            () => service.ImportAsync(stream));

        Assert.Equal(expectedError, exception.ErrorCode);
    }

    [Theory]
    [InlineData("", "cat", 22, AuthenticationMethod.Password, ProfileBundleErrorCode.InvalidProfile)]
    [InlineData("host.example.test", "", 22, AuthenticationMethod.Password, ProfileBundleErrorCode.InvalidProfile)]
    [InlineData("host.example.test", "cat", 0, AuthenticationMethod.Password, ProfileBundleErrorCode.InvalidProfile)]
    [InlineData("host.example.test", "cat", 22, (AuthenticationMethod)999, ProfileBundleErrorCode.InvalidFormat)]
    public async Task Import_ValidatesProfileIdentityAndAuthentication(
        string host,
        string username,
        int port,
        AuthenticationMethod authenticationMethod,
        ProfileBundleErrorCode expectedError)
    {
        var bundle = new ProfileBundle
        {
            Format = ProfileBundle.FormatIdentifier,
            Version = ProfileBundle.CurrentVersion,
            ExportedAtUtc = DateTimeOffset.UtcNow,
            Profiles =
            [
                new ProfileBundleEntry
                {
                    Name = "Invalid input",
                    Host = host,
                    Port = port,
                    Username = username,
                    AuthenticationMethod = authenticationMethod,
                },
            ],
        };
        var payload = JsonSerializer.SerializeToUtf8Bytes(
            bundle,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        await using var stream = new MemoryStream(payload);
        var service = new ProfileBundleService(CreateStore("validation-destination"));

        var exception = await Assert.ThrowsAsync<ProfileBundleException>(
            () => service.ImportAsync(stream));

        Assert.Equal(expectedError, exception.ErrorCode);
    }

    [Fact]
    public async Task Import_SkipsExistingAndInBundleDuplicatesByConnectionIdentity()
    {
        var sourceStore = CreateStore("duplicate-source");
        await sourceStore.SaveAsync(CreatePasswordProfile("existing.example.test", "cat"));
        await sourceStore.SaveAsync(CreatePasswordProfile("new.example.test", "cat"));
        await sourceStore.SaveAsync(CreatePasswordProfile("NEW.EXAMPLE.TEST.", "cat"));

        await using var stream = new MemoryStream();
        await new ProfileBundleService(sourceStore).ExportAsync(stream);
        stream.Position = 0;

        var destinationStore = CreateStore("duplicate-destination");
        await destinationStore.SaveAsync(CreatePasswordProfile("EXISTING.EXAMPLE.TEST.", "cat"));
        var result = await new ProfileBundleService(destinationStore).ImportAsync(stream);

        Assert.Equal(1, result.ImportedCount);
        Assert.Equal(2, result.SkippedCount);
        Assert.Equal(2, (await destinationStore.GetAllAsync()).Count);
    }

    [Fact]
    public async Task Import_RejectsUnknownCredentialFieldInsteadOfSilentlyAcceptingIt()
    {
        const string json = """
            {
              "format": "meowssh.profile-bundle",
              "version": 1,
              "exportedAtUtc": "2026-01-01T00:00:00Z",
              "profiles": [
                {
                  "name": "host",
                  "host": "host.example.test",
                  "port": 22,
                  "username": "cat",
                  "authenticationMethod": "Password",
                  "credentialKey": "must-not-be-imported"
                }
              ]
            }
            """;
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        var exception = await Assert.ThrowsAsync<ProfileBundleException>(
            () => new ProfileBundleService(CreateStore("unknown-field")).ImportAsync(stream));

        Assert.Equal(ProfileBundleErrorCode.InvalidFormat, exception.ErrorCode);
        Assert.Empty(await CreateStore("unknown-field").GetAllAsync());
    }

    private JsonProfileStore CreateStore(string name) =>
        new(new AppPaths(Path.Combine(_directory, name)));

    private static ConnectionProfile CreatePasswordProfile(string host, string username) =>
        new()
        {
            Name = host,
            Host = host,
            Username = username,
            AuthenticationMethod = AuthenticationMethod.Password,
            CredentialKey = $"credential:{Guid.NewGuid():N}",
        };
}
