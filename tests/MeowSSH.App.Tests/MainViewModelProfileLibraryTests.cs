using System.Runtime.CompilerServices;
using MeowSSH.App.ViewModels;
using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;
using MeowSSH.Infrastructure.Persistence;
using Xunit;

namespace MeowSSH.App.Tests;

public sealed class MainViewModelProfileLibraryTests
{
    [Fact]
    public async Task Filters_Counts_AndSortsProfiles_WithDescriptionSearch()
    {
        var older = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var newer = older.AddDays(1);
        await using var context = TestContext.Create(
            new ConnectionProfile
            {
                Name = "Alpha",
                Host = "alpha.example.test",
                Username = "meow",
                IsFavorite = true,
                LastConnectedAtUtc = older,
            },
            new ConnectionProfile
            {
                Name = "Beta",
                Host = "beta.example.test",
                Username = "meow",
                LastConnectedAtUtc = newer,
            },
            new ConnectionProfile
            {
                Name = "Gamma",
                Host = "gamma.example.test",
                Username = "meow",
                IsFavorite = true,
            },
            new ConnectionProfile
            {
                Name = "Delta",
                Host = "delta.example.test",
                Username = "meow",
                Description = "Maintenance target",
            });

        await context.ViewModel.InitializeAsync();

        Assert.Equal(4, context.ViewModel.TotalProfileCount);
        Assert.Equal(2, context.ViewModel.FavoriteProfileCount);
        Assert.Equal(2, context.ViewModel.RecentProfileCount);
        Assert.Equal(
            new[] { "Alpha", "Gamma", "Beta", "Delta" },
            context.ViewModel.VisibleProfiles.Select(profile => profile.Name));
        Assert.Equal(
            new[] { "Alpha", "Beta" },
            context.ViewModel.RecentProfiles.Select(profile => profile.Name));

        context.ViewModel.SetProfileFilterCommand.Execute(ProfileFilterMode.Favorites);
        Assert.Equal(
            new[] { "Alpha", "Gamma" },
            context.ViewModel.VisibleProfiles.Select(profile => profile.Name));

        context.ViewModel.SetProfileFilterCommand.Execute(ProfileFilterMode.Recent);
        Assert.Equal(
            new[] { "Alpha", "Beta" },
            context.ViewModel.VisibleProfiles.Select(profile => profile.Name));

        context.ViewModel.SetProfileFilterCommand.Execute(ProfileFilterMode.All);
        context.ViewModel.SearchText = "maintenance";
        Assert.Equal("Delta", Assert.Single(context.ViewModel.VisibleProfiles).Name);
    }

    [Fact]
    public async Task ToggleFavorite_AndDuplicate_PersistIndependentProfileWithoutSecret()
    {
        var source = new ConnectionProfile
        {
            Name = "Production",
            Host = "prod.example.test",
            Username = "meow",
            CredentialKey = "meowssh/profile/original",
            LastConnectedAtUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
            ConnectionCount = 7,
        };
        await using var context = TestContext.Create(source);
        await context.ViewModel.InitializeAsync();

        await context.ViewModel.ToggleFavoriteProfileCommand.ExecuteAsync(source);

        var favorite = Assert.Single(context.ViewModel.Profiles);
        Assert.True(favorite.IsFavorite);
        Assert.Equal(1, context.ProfileStore.SaveCount);
        Assert.Equal(1, context.ViewModel.FavoriteProfileCount);

        await context.ViewModel.DuplicateProfileCommand.ExecuteAsync(favorite);

        Assert.Equal(2, context.ViewModel.Profiles.Count);
        Assert.Equal(2, context.ProfileStore.SaveCount);
        var duplicate = Assert.Single(context.ViewModel.Profiles, profile => profile.Id != favorite.Id);
        Assert.Contains("副本", duplicate.Name, StringComparison.Ordinal);
        Assert.NotEqual(favorite.CredentialKey, duplicate.CredentialKey);
        Assert.StartsWith("meowssh/profile/", duplicate.CredentialKey, StringComparison.Ordinal);
        Assert.False(duplicate.IsFavorite);
        Assert.Null(duplicate.LastConnectedAtUtc);
        Assert.Equal(0, duplicate.ConnectionCount);
        Assert.Equal(0, context.SecretStore.SetCount);
        Assert.Equal(ProfileFilterMode.All, context.ViewModel.CurrentProfileFilterMode);
        Assert.Equal(duplicate.Id, context.ViewModel.SelectedProfile?.Id);
    }

    [Fact]
    public async Task SuccessfulAttach_RecordsUsageOnlyForSavedProfile()
    {
        var saved = new ConnectionProfile
        {
            Name = "Saved",
            Host = "saved.example.test",
            Username = "meow",
            ConnectionCount = 2,
        };
        await using var context = TestContext.Create(saved);
        await context.ViewModel.InitializeAsync();
        var before = DateTimeOffset.UtcNow;

        await context.ViewModel.ConnectProfileCommand.ExecuteAsync(saved);

        var after = DateTimeOffset.UtcNow;
        var updated = Assert.Single(context.ViewModel.Profiles);
        Assert.Equal(3, updated.ConnectionCount);
        Assert.InRange(updated.LastConnectedAtUtc!.Value, before, after);
        Assert.Equal(1, context.ViewModel.RecentProfileCount);
        Assert.Equal(1, context.ProfileStore.SaveCount);

        var unsaved = new ConnectionProfile
        {
            Name = "One-off",
            Host = "one-off.example.test",
            Username = "meow",
        };
        await context.ViewModel.ConnectProfileCommand.ExecuteAsync(unsaved);

        Assert.Single(context.ProfileStore.Profiles);
        Assert.Equal(1, context.ProfileStore.SaveCount);
    }

    [Fact]
    public async Task FailedConnection_DoesNotRecordUsage()
    {
        var profile = new ConnectionProfile
        {
            Name = "Offline",
            Host = "offline.example.test",
            Username = "meow",
        };
        await using var context = TestContext.Create(profile, failConnections: true);
        await context.ViewModel.InitializeAsync();

        await context.ViewModel.ConnectProfileCommand.ExecuteAsync(profile);

        var unchanged = Assert.Single(context.ViewModel.Profiles);
        Assert.Equal(0, unchanged.ConnectionCount);
        Assert.Null(unchanged.LastConnectedAtUtc);
        Assert.Equal(0, context.ProfileStore.SaveCount);
        Assert.Equal(SessionConnectionState.Faulted, Assert.Single(context.ViewModel.Tabs).State);
    }

    private sealed class TestContext : IAsyncDisposable
    {
        private TestContext(
            string dataDirectory,
            MutableProfileStore profileStore,
            RecordingSecretStore secretStore,
            MainViewModel viewModel)
        {
            DataDirectory = dataDirectory;
            ProfileStore = profileStore;
            SecretStore = secretStore;
            ViewModel = viewModel;
        }

        public string DataDirectory { get; }

        public MutableProfileStore ProfileStore { get; }

        public RecordingSecretStore SecretStore { get; }

        public MainViewModel ViewModel { get; }

        public static TestContext Create(params ConnectionProfile[] profiles) =>
            Create(profiles, failConnections: false);

        public static TestContext Create(ConnectionProfile profile, bool failConnections) =>
            Create(new[] { profile }, failConnections);

        private static TestContext Create(
            IReadOnlyList<ConnectionProfile> profiles,
            bool failConnections)
        {
            var dataDirectory = Path.Combine(
                Path.GetTempPath(),
                "MeowSSH.App.Tests",
                Guid.NewGuid().ToString("N"));
            var profileStore = new MutableProfileStore(profiles);
            var secretStore = new RecordingSecretStore();
            var viewModel = new MainViewModel(
                profileStore,
                new EmptyKnownHostStore(),
                secretStore,
                new FakeSessionFactory(failConnections),
                new JsonSettingsStore(new AppPaths(dataDirectory)));
            return new TestContext(dataDirectory, profileStore, secretStore, viewModel);
        }

        public async ValueTask DisposeAsync()
        {
            await ViewModel.DisposeAsync();
            if (Directory.Exists(DataDirectory))
            {
                Directory.Delete(DataDirectory, recursive: true);
            }
        }
    }

    private sealed class MutableProfileStore(IEnumerable<ConnectionProfile> profiles) : IProfileStore
    {
        private readonly List<ConnectionProfile> _profiles = profiles.ToList();

        public IReadOnlyList<ConnectionProfile> Profiles => _profiles;

        public int SaveCount { get; private set; }

        public Task<IReadOnlyList<ConnectionProfile>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConnectionProfile>>(_profiles.ToArray());

        public Task<ConnectionProfile?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_profiles.FirstOrDefault(profile => profile.Id == id));

        public Task SaveAsync(
            ConnectionProfile profile,
            CancellationToken cancellationToken = default)
        {
            SaveCount++;
            var index = _profiles.FindIndex(item => item.Id == profile.Id);
            if (index >= 0)
            {
                _profiles[index] = profile;
            }
            else
            {
                _profiles.Add(profile);
            }

            return Task.CompletedTask;
        }

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_profiles.RemoveAll(profile => profile.Id == id) > 0);
    }

    private sealed class RecordingSecretStore : ISecretStore
    {
        public int SetCount { get; private set; }

        public ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(false);

        public ValueTask<string?> GetAsync(
            string key,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<string?>(null);

        public ValueTask SetAsync(
            string key,
            string secret,
            CancellationToken cancellationToken = default)
        {
            SetCount++;
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> DeleteAsync(
            string key,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(false);
    }

    private sealed class EmptyKnownHostStore : IKnownHostStore
    {
        public Task<IReadOnlyList<KnownHostRecord>> GetAllAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KnownHostRecord>>([]);

        public Task<KnownHostRecord?> GetAsync(
            string host,
            int port,
            string keyAlgorithm,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KnownHostRecord?>(null);

        public Task SaveAsync(
            KnownHostRecord record,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<bool> DeleteAsync(
            string host,
            int port,
            string keyAlgorithm,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private sealed class FakeSessionFactory(bool failConnections) : ISshSessionFactory
    {
        public Task<ISshSession> ConnectAsync(
            ConnectionProfile profile,
            string? credentialSecret,
            HostKeyDecisionCallback hostKeyDecisionCallback,
            CancellationToken cancellationToken = default) =>
            failConnections
                ? Task.FromException<ISshSession>(new InvalidOperationException("offline"))
                : Task.FromResult<ISshSession>(new FakeSession(profile));
    }

    private sealed class FakeSession(ConnectionProfile profile) : ISshSession
    {
        public Guid Id { get; } = Guid.NewGuid();

        public ConnectionProfile Profile { get; } = profile;

        public SessionConnectionState State { get; private set; } = SessionConnectionState.Connected;

        public event EventHandler<SessionStateChangedEventArgs>? StateChanged;

        public async IAsyncEnumerable<ReadOnlyMemory<byte>> ReadOutputAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }

        public ValueTask SendAsync(
            ReadOnlyMemory<byte> data,
            CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public ValueTask ResizeAsync(
            TerminalSize size,
            CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            var previous = State;
            State = SessionConnectionState.Disconnected;
            StateChanged?.Invoke(
                this,
                new SessionStateChangedEventArgs(previous, SessionConnectionState.Disconnected));
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            State = SessionConnectionState.Disconnected;
            return ValueTask.CompletedTask;
        }
    }
}
