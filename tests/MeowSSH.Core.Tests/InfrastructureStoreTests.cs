using MeowSSH.Core.Models;
using MeowSSH.Infrastructure.Persistence;
using MeowSSH.Infrastructure.Security;

namespace MeowSSH.Core.Tests;

public sealed class InfrastructureStoreTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "MeowSSH.Tests",
        Guid.NewGuid().ToString("N"));

    private AppPaths Paths => new(_directory);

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
    public async Task ProfileStore_RoundTripsAndUpdatesByStableId()
    {
        var store = new JsonProfileStore(Paths);
        var id = Guid.NewGuid();
        var original = new ConnectionProfile
        {
            Id = id,
            Name = "staging",
            Host = "stage.example.test",
            Username = "meow",
            CredentialKey = $"meowssh/profile/{id:N}",
            AuthenticationMethod = AuthenticationMethod.PrivateKey,
            PrivateKeyPath = "/keys/id_ed25519",
            Tags = new List<string> { "测试", "数据库" },
        };

        await store.SaveAsync(original);
        await store.SaveAsync(original with { Name = "staging-db" });

        var profiles = await store.GetAllAsync();
        var json = await File.ReadAllTextAsync(Paths.ProfilesFile);
        var loaded = Assert.Single(profiles);
        Assert.Equal("staging-db", loaded.Name);
        Assert.Equal(original.CredentialKey, loaded.CredentialKey);
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passphrase", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task KnownHostStore_NormalizesHostnameAndReplacesMatchingAlgorithm()
    {
        var store = new JsonKnownHostStore(Paths);
        var original = new KnownHostRecord
        {
            Host = "Example.Test.",
            Port = 22,
            KeyAlgorithm = "ssh-ed25519",
            PublicKeyBase64 = "AQID",
            FingerprintSha256 = "SHA256:first",
        };

        await store.SaveAsync(original);
        await store.SaveAsync(original with
        {
            Id = Guid.NewGuid(),
            PublicKeyBase64 = "BAUG",
            FingerprintSha256 = "SHA256:second",
        });

        var loaded = await store.GetAsync("EXAMPLE.TEST", 22, "ssh-ed25519");
        Assert.NotNull(loaded);
        Assert.Equal("example.test", loaded.Host);
        Assert.Equal("BAUG", loaded.PublicKeyBase64);
        Assert.Single(await store.GetAllAsync());
    }

    [Fact]
    public async Task SettingsStore_RoundTripsThemeAndTerminalPreferences()
    {
        var store = new JsonSettingsStore(Paths);
        var settings = new AppSettings
        {
            Theme = ThemePreference.Dark,
            TerminalFontSize = 15,
            TerminalScrollbackLines = 24_000,
        };

        await store.SaveAsync(settings);
        var loaded = await store.LoadAsync();

        Assert.Equal(ThemePreference.Dark, loaded.Theme);
        Assert.Equal(15, loaded.TerminalFontSize);
        Assert.Equal(24_000, loaded.TerminalScrollbackLines);
    }

    [Fact]
    public async Task MemorySecretStore_NeverClaimsPersistentAvailability()
    {
        var store = new MemorySecretStore();

        Assert.False(await store.IsAvailableAsync());
        await store.SetAsync("profile", "secret-value");
        Assert.Equal("secret-value", await store.GetAsync("profile"));
        Assert.True(await store.DeleteAsync("profile"));
        Assert.Null(await store.GetAsync("profile"));
    }
}
