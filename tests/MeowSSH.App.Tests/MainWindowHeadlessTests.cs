using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MeowSSH.App.Controls;
using MeowSSH.App.ViewModels;
using MeowSSH.App.Views;
using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;
using MeowSSH.Infrastructure.Persistence;
using Xunit;

namespace MeowSSH.App.Tests;

public sealed class MainWindowHeadlessTests
{
    [AvaloniaFact]
    public async Task MainWindow_Loads_ProductionXaml_WithKeyControls()
    {
        using var context = TestContext.Create();
        await context.ViewModel.InitializeAsync();

        var window = new MainWindow
        {
            DataContext = context.ViewModel,
        };

        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.NotNull(window.FindControl<TextBox>("QuickConnectBox"));
            Assert.NotNull(window.FindControl<ListBox>("ProfilesListBox"));
            Assert.NotNull(window.FindControl<TextBox>("SessionSearchBox"));
            Assert.NotNull(window.FindControl<Button>("CommandPaletteButton"));
            Assert.NotNull(window.FindControl<Border>("TerminalSearchPanel"));
            Assert.NotNull(window.Icon);
            Assert.Equal(
                VerticalAlignment.Center,
                window.FindControl<Button>("HeaderNewConnectionButton")?.VerticalContentAlignment);
            Assert.Equal(
                VerticalAlignment.Center,
                window.FindControl<ToggleButton>("AllProfilesFilter")?.VerticalContentAlignment);
            Assert.Equal(
                VerticalAlignment.Center,
                window.FindControl<TextBox>("QuickConnectBox")?.VerticalContentAlignment);
            Assert.Equal("MeowSSH", window.Title);
            Assert.Single(context.ViewModel.VisibleProfiles);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            await context.ViewModel.DisposeAsync();
        }
    }

    [AvaloniaFact]
    public async Task MainWindow_Renders_Light_And_Dark_Themes()
    {
        using var context = TestContext.Create();
        await context.ViewModel.InitializeAsync();

        var window = new MainWindow
        {
            Width = 1180,
            Height = 720,
            DataContext = context.ViewModel,
        };

        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var repositoryRoot = FindRepositoryRoot();
            var previewDirectory = Directory.CreateDirectory(
                Path.Combine(repositoryRoot.FullName, "artifacts", "ui-preview"));

            CaptureTheme(window, context.ViewModel, ThemeVariant.Light,
                Path.Combine(previewDirectory.FullName, "meowssh-day.png"));
            CaptureTheme(window, context.ViewModel, ThemeVariant.Dark,
                Path.Combine(previewDirectory.FullName, "meowssh-night.png"));

            window.Width = 980;
            window.Height = 620;
            CaptureTheme(window, context.ViewModel, ThemeVariant.Light,
                Path.Combine(previewDirectory.FullName, "meowssh-minimum.png"));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            await context.ViewModel.DisposeAsync();
        }
    }

    [AvaloniaFact]
    public async Task MainWindow_Renders_RealTerminalSurface_WithAnsiContent()
    {
        using var context = TestContext.Create();
        await context.ViewModel.InitializeAsync();
        var profile = new ConnectionProfile
        {
            Name = "terminal-preview",
            Host = "preview.invalid",
            Username = "meow",
        };
        var tab = new TerminalTabViewModel(profile, scrollbackLines: 1_000);
        tab.Buffer.Write("\r\n\x1b[38;5;114mmeow@preview\x1b[0m:\x1b[38;5;111m~/deploy\x1b[0m$ ");
        tab.Buffer.Write("kubectl get pods\r\n");
        tab.Buffer.Write("NAME              READY   STATUS    RESTARTS   AGE\r\n");
        tab.Buffer.Write("meow-api-7f9d     1/1     Running   0          2m\r\n");
        context.ViewModel.Tabs.Add(tab);
        context.ViewModel.SelectedTab = tab;

        var window = new MainWindow
        {
            Width = 1180,
            Height = 720,
            DataContext = context.ViewModel,
        };

        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var terminalView = Assert.Single(window.GetVisualDescendants().OfType<TerminalView>());
            Assert.Same(tab.Buffer, terminalView.Buffer);
            Assert.True(terminalView.Bounds.Width > 500, $"Terminal width was {terminalView.Bounds.Width}.");
            Assert.True(terminalView.Bounds.Height > 400, $"Terminal height was {terminalView.Bounds.Height}.");
            Assert.Contains("kubectl get pods", tab.Buffer.GetText(includeScrollback: true));
            var visibleText = string.Join(
                '\n',
                tab.Buffer.SnapshotViewport().Lines.Select(line =>
                    string.Concat(line.Cells.Where(cell => !cell.IsContinuation).Select(cell => cell.Text))));
            Assert.True(
                visibleText.Contains("kubectl get pods", StringComparison.Ordinal),
                $"Visible terminal lost current output. Rows={tab.Buffer.Rows}, " +
                $"Scrollback={tab.Buffer.ScrollbackLineCount}, Bounds={terminalView.Bounds}.");
            terminalView.InvalidateVisual();

            var repositoryRoot = FindRepositoryRoot();
            var previewDirectory = Directory.CreateDirectory(
                Path.Combine(repositoryRoot.FullName, "artifacts", "ui-preview"));
            CaptureTheme(window, context.ViewModel, ThemeVariant.Dark,
                Path.Combine(previewDirectory.FullName, "meowssh-terminal.png"));

            tab.SearchQuery = "meow";
            tab.OpenSearchCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var searchPanel = window.FindControl<Border>("TerminalSearchPanel");
            var contentHost = window.FindControl<ContentControl>("TerminalContentHost");
            Assert.True(searchPanel?.IsVisible);
            Assert.NotNull(window.FindControl<TextBox>("TerminalSearchBox"));
            Assert.NotNull(contentHost);
            Assert.True(
                contentHost.Bounds.Y >= searchPanel!.Bounds.Bottom,
                $"Terminal search overlapped the terminal surface. Search={searchPanel.Bounds}, Content={contentHost.Bounds}.");
            CaptureTheme(window, context.ViewModel, ThemeVariant.Dark,
                Path.Combine(previewDirectory.FullName, "meowssh-terminal-search.png"));
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            await context.ViewModel.DisposeAsync();
        }
    }

    private static void CaptureTheme(
        MainWindow window,
        MainViewModel viewModel,
        ThemeVariant theme,
        string outputPath)
    {
        Application.Current!.RequestedThemeVariant = theme;
        window.RequestedThemeVariant = theme;
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(60);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        Assert.Equal(theme, window.ActualThemeVariant);
        Assert.Equal(theme == ThemeVariant.Light, viewModel.IsLightTheme);

        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Assert.True(frame.PixelSize.Width > 0);
        Assert.True(frame.PixelSize.Height > 0);
        frame.Save(outputPath, PngBitmapEncoderOptions.Default);
        Assert.True(new FileInfo(outputPath).Length > 0);
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MeowSSH.slnx")))
            {
                return directory;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the MeowSSH repository root.");
    }

    private sealed class TestContext : IDisposable
    {
        private TestContext(string dataDirectory, MainViewModel viewModel)
        {
            DataDirectory = dataDirectory;
            ViewModel = viewModel;
        }

        public string DataDirectory { get; }

        public MainViewModel ViewModel { get; }

        public static TestContext Create()
        {
            var dataDirectory = Path.Combine(
                Path.GetTempPath(),
                "MeowSSH.App.Tests",
                Guid.NewGuid().ToString("N"));
            var paths = new AppPaths(dataDirectory);
            var profile = new ConnectionProfile
            {
                Id = Guid.Parse("9b90ba1f-b65c-45a4-b89c-c32c7f6221f4"),
                Name = "Test host",
                Host = "example.invalid",
                Username = "meow",
            };
            var viewModel = new MainViewModel(
                new FakeProfileStore(profile),
                new FakeKnownHostStore(),
                new FakeSecretStore(),
                new RejectingSessionFactory(),
                new JsonSettingsStore(paths));

            return new TestContext(dataDirectory, viewModel);
        }

        public void Dispose()
        {
            if (Directory.Exists(DataDirectory))
            {
                Directory.Delete(DataDirectory, recursive: true);
            }
        }
    }

    private sealed class FakeProfileStore(params ConnectionProfile[] profiles) : IProfileStore
    {
        private readonly IReadOnlyList<ConnectionProfile> _profiles = profiles;

        public Task<IReadOnlyList<ConnectionProfile>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(_profiles);

        public Task<ConnectionProfile?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_profiles.FirstOrDefault(profile => profile.Id == id));

        public Task SaveAsync(ConnectionProfile profile, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private sealed class FakeKnownHostStore : IKnownHostStore
    {
        public Task<IReadOnlyList<KnownHostRecord>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KnownHostRecord>>([]);

        public Task<KnownHostRecord?> GetAsync(
            string host,
            int port,
            string keyAlgorithm,
            CancellationToken cancellationToken = default) => Task.FromResult<KnownHostRecord?>(null);

        public Task SaveAsync(KnownHostRecord record, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<bool> DeleteAsync(
            string host,
            int port,
            string keyAlgorithm,
            CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        public ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(false);

        public ValueTask<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<string?>(null);

        public ValueTask SetAsync(string key, string secret, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public ValueTask<bool> DeleteAsync(string key, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(false);
    }

    private sealed class RejectingSessionFactory : ISshSessionFactory
    {
        public Task<ISshSession> ConnectAsync(
            ConnectionProfile profile,
            string? credentialSecret,
            HostKeyDecisionCallback hostKeyDecisionCallback,
            CancellationToken cancellationToken = default) =>
            Task.FromException<ISshSession>(
                new InvalidOperationException("Headless UI tests never open network connections."));
    }
}
