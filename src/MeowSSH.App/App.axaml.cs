using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MeowSSH.App.ViewModels;
using MeowSSH.App.Views;
using MeowSSH.Infrastructure.Persistence;
using MeowSSH.Infrastructure.Security;
using MeowSSH.Infrastructure.Ssh;

namespace MeowSSH.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var paths = new AppPaths();
            paths.EnsureCreated();
            var viewModel = new MainViewModel(
                new JsonProfileStore(paths),
                new JsonKnownHostStore(paths),
                new MemorySecretStore(),
                new SshSessionFactory(),
                new JsonSettingsStore(paths));

            desktop.MainWindow = new MainWindow
            {
                DataContext = viewModel,
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
