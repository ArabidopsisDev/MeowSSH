using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using MeowSSH.App.ViewModels;
using MeowSSH.App.Views;
using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;
using Xunit;

namespace MeowSSH.App.Tests;

public sealed class KnownHostManagerTests
{
    [Fact]
    public async Task ViewModel_UsesSafeProjectionAndFiltersHostAlgorithmAndFingerprint()
    {
        var store = new FakeKnownHostStore(CreateRecords());
        var viewModel = new KnownHostManagerViewModel(store);

        await viewModel.LoadAsync(global::Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(2, viewModel.VisibleHosts.Count);
        Assert.DoesNotContain(
            typeof(KnownHostListItemViewModel).GetProperties(),
            property => property.Name.Contains("PublicKey", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            typeof(KnownHostListItemViewModel).GetProperties(),
            property => property.Name.Contains("Base64", StringComparison.OrdinalIgnoreCase));

        viewModel.Query = "ED25519";
        Assert.Single(viewModel.VisibleHosts);
        Assert.Equal("cat.example.test:22", viewModel.VisibleHosts[0].Endpoint);

        viewModel.Query = "second-fingerprint";
        Assert.Single(viewModel.VisibleHosts);
        Assert.Equal("db.example.test:2222", viewModel.VisibleHosts[0].Endpoint);
    }

    [Fact]
    public async Task Delete_UsesExactKnownHostIdentityAndImmediatelyReloads()
    {
        var store = new FakeKnownHostStore(CreateRecords());
        var viewModel = new KnownHostManagerViewModel(store);
        await viewModel.LoadAsync(global::Xunit.TestContext.Current.CancellationToken);
        var item = Assert.Single(viewModel.VisibleHosts, host => host.Host == "db.example.test");

        var deleted = await viewModel.DeleteAsync(
            item,
            global::Xunit.TestContext.Current.CancellationToken);

        Assert.True(deleted);
        Assert.Equal(("db.example.test", 2222, "rsa-sha2-512"), Assert.Single(store.DeleteCalls));
        Assert.Single(viewModel.VisibleHosts);
        Assert.DoesNotContain(viewModel.VisibleHosts, host => host.Host == "db.example.test");
        Assert.True(store.GetAllCallCount >= 2);
    }

    [AvaloniaFact]
    public async Task Window_LoadsProfessionalKnownHostControlsWithoutPublicKeyMaterial()
    {
        var viewModel = new KnownHostManagerViewModel(new FakeKnownHostStore(CreateRecords()));
        await viewModel.LoadAsync(global::Xunit.TestContext.Current.CancellationToken);
        var window = new KnownHostManagerWindow
        {
            DataContext = viewModel,
        };

        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var search = window.FindControl<TextBox>("KnownHostsSearchBox");
            var list = window.FindControl<ListBox>("KnownHostsList");
            Assert.NotNull(search);
            Assert.NotNull(list);
            Assert.NotNull(window.FindControl<StackPanel>("EmptyStatePanel"));
            Assert.NotNull(window.FindControl<TextBlock>("KnownHostsCountText"));
            Assert.NotNull(window.FindControl<TextBlock>("StatusText"));
            Assert.Equal(2, list.ItemCount);
            Assert.DoesNotContain(
                viewModel.VisibleHosts.SelectMany(item => new[]
                {
                    item.Endpoint,
                    item.KeyAlgorithm,
                    item.FingerprintSha256,
                }),
                value => value.Contains("AAAAB3Nza", StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static KnownHostRecord[] CreateRecords() =>
    [
        new KnownHostRecord
        {
            Host = "cat.example.test",
            Port = 22,
            KeyAlgorithm = "ssh-ed25519",
            PublicKeyBase64 = "AAAAB3Nza-first-public-key-must-stay-hidden",
            FingerprintSha256 = "SHA256:first-fingerprint",
            FirstSeenAtUtc = DateTimeOffset.Parse("2026-01-02T03:04:00Z"),
            LastSeenAtUtc = DateTimeOffset.Parse("2026-07-08T09:10:00Z"),
        },
        new KnownHostRecord
        {
            Host = "db.example.test",
            Port = 2222,
            KeyAlgorithm = "rsa-sha2-512",
            PublicKeyBase64 = "AAAAB3Nza-second-public-key-must-stay-hidden",
            FingerprintSha256 = "SHA256:second-fingerprint",
            FirstSeenAtUtc = DateTimeOffset.Parse("2026-02-03T04:05:00Z"),
            LastSeenAtUtc = DateTimeOffset.Parse("2026-08-09T10:11:00Z"),
        },
    ];

    private sealed class FakeKnownHostStore(IEnumerable<KnownHostRecord> records) : IKnownHostStore
    {
        private readonly List<KnownHostRecord> _records = records.ToList();

        public int GetAllCallCount { get; private set; }

        public List<(string Host, int Port, string Algorithm)> DeleteCalls { get; } = new();

        public Task<IReadOnlyList<KnownHostRecord>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            GetAllCallCount++;
            return Task.FromResult<IReadOnlyList<KnownHostRecord>>(_records.ToArray());
        }

        public Task<KnownHostRecord?> GetAsync(
            string host,
            int port,
            string keyAlgorithm,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_records.FirstOrDefault(record =>
                record.Port == port
                && record.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
                && record.KeyAlgorithm.Equals(keyAlgorithm, StringComparison.OrdinalIgnoreCase)));

        public Task SaveAsync(
            KnownHostRecord record,
            CancellationToken cancellationToken = default)
        {
            _records.Add(record);
            return Task.CompletedTask;
        }

        public Task<bool> DeleteAsync(
            string host,
            int port,
            string keyAlgorithm,
            CancellationToken cancellationToken = default)
        {
            DeleteCalls.Add((host, port, keyAlgorithm));
            return Task.FromResult(_records.RemoveAll(record =>
                record.Port == port
                && record.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
                && record.KeyAlgorithm.Equals(keyAlgorithm, StringComparison.OrdinalIgnoreCase)) > 0);
        }
    }
}
