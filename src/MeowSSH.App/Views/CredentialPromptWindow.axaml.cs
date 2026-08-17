using Avalonia.Controls;
using Avalonia.Interactivity;
using MeowSSH.App.ViewModels;
using MeowSSH.Core.Models;

namespace MeowSSH.App.Views;

public partial class CredentialPromptWindow : Window
{
    public CredentialPromptWindow()
    {
        InitializeComponent();
    }

    public CredentialPromptWindow(ConnectionProfile profile)
        : this()
    {
        HeadingText.Text = profile.AuthenticationMethod == AuthenticationMethod.PrivateKey
            ? "输入私钥口令"
            : "输入 SSH 密码";
        DescriptionText.Text = $"{profile.Username}@{profile.Host}:{profile.Port}";
    }

    public static Task<CredentialPromptResult?> ShowAsync(Window owner, ConnectionProfile profile) =>
        new CredentialPromptWindow(profile).ShowDialog<CredentialPromptResult?>(owner);

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);

    private void Continue_Click(object? sender, RoutedEventArgs e) =>
        Close(new CredentialPromptResult(SecretBox.Text, RememberCheckBox.IsChecked == true));
}
