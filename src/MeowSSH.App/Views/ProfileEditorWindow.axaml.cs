using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MeowSSH.App.ViewModels;
using MeowSSH.Core.Models;

namespace MeowSSH.App.Views;

public partial class ProfileEditorWindow : Window
{
    private readonly ConnectionProfile _profile;

    public ProfileEditorWindow()
        : this(new ConnectionProfile(), false)
    {
    }

    public ProfileEditorWindow(ConnectionProfile profile, bool quickConnect)
    {
        _profile = profile;
        InitializeComponent();
        var isExistingProfile = !string.IsNullOrWhiteSpace(profile.Host);
        Title = quickConnect ? "快速连接" : isExistingProfile ? "编辑会话" : "新建会话";
        HeadingText.Text = Title;
        NameBox.Text = profile.Name;
        HostBox.Text = profile.Host;
        PortBox.Text = profile.Port.ToString();
        UsernameBox.Text = profile.Username;
        AuthenticationBox.SelectedIndex = profile.AuthenticationMethod switch
        {
            AuthenticationMethod.Password => 0,
            AuthenticationMethod.PrivateKey => 1,
            AuthenticationMethod.KeyboardInteractive => 2,
            _ => 0,
        };
        PrivateKeyBox.Text = profile.PrivateKeyPath;
        TagsBox.Text = string.Join(", ", profile.Tags);
        StartupCommandBox.Text = profile.StartupCommand;
        KeepAliveBox.Text = profile.KeepAliveSeconds.ToString();
        SaveProfileCheckBox.IsChecked = !quickConnect;
        SaveButton.IsVisible = !quickConnect;
        SaveAndConnectButton.Content = quickConnect ? "连接" : "保存并连接";
        UpdateAuthenticationFields();
    }

    public static Task<ProfileEditorResult?> ShowAsync(
        Window owner,
        ConnectionProfile? profile,
        bool quickConnect) =>
        new ProfileEditorWindow(profile ?? new ConnectionProfile(), quickConnect)
            .ShowDialog<ProfileEditorResult?>(owner);

    private void AuthenticationBox_SelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        UpdateAuthenticationFields();

    private void UpdateAuthenticationFields()
    {
        if (PrivateKeyBox is null
            || PrivateKeyLabel is null
            || PrivateKeyPanel is null
            || ChoosePrivateKeyButton is null
            || SecretLabel is null
            || SecretBox is null)
        {
            return;
        }

        var isPrivateKey = AuthenticationBox.SelectedIndex == 1;
        PrivateKeyLabel.IsVisible = isPrivateKey;
        PrivateKeyPanel.IsVisible = isPrivateKey;
        PrivateKeyBox.IsEnabled = isPrivateKey;
        ChoosePrivateKeyButton.IsEnabled = isPrivateKey;
        SecretLabel.Text = AuthenticationBox.SelectedIndex switch
        {
            1 => "私钥口令（可选）",
            2 => "交互响应",
            _ => "密码",
        };
        SecretBox.PlaceholderText = AuthenticationBox.SelectedIndex == 2
            ? "用于服务器的键盘交互提示"
            : string.Empty;
    }

    private async void ChoosePrivateKey_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 SSH 私钥",
            AllowMultiple = false,
            FileTypeFilter = new[] { FilePickerFileTypes.All },
        });
        if (files.Count > 0)
        {
            PrivateKeyBox.Text = files[0].Path.LocalPath;
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);

    private void Save_Click(object? sender, RoutedEventArgs e) => Complete(connect: false);

    private void SaveAndConnect_Click(object? sender, RoutedEventArgs e) => Complete(connect: true);

    private void Complete(bool connect)
    {
        ValidationText.Text = string.Empty;
        if (string.IsNullOrWhiteSpace(HostBox.Text))
        {
            ValidationText.Text = "请输入 SSH 主机。";
            return;
        }

        if (string.IsNullOrWhiteSpace(UsernameBox.Text))
        {
            ValidationText.Text = "请输入用户名。";
            return;
        }

        if (!int.TryParse(PortBox.Text, out var port) || port is < 1 or > 65535)
        {
            ValidationText.Text = "端口必须在 1–65535 之间。";
            return;
        }

        if (!int.TryParse(KeepAliveBox.Text, out var keepAlive) || keepAlive is < 0 or > 3600)
        {
            ValidationText.Text = "保活间隔必须在 0–3600 秒之间。";
            return;
        }

        var authentication = AuthenticationBox.SelectedIndex switch
        {
            1 => AuthenticationMethod.PrivateKey,
            2 => AuthenticationMethod.KeyboardInteractive,
            _ => AuthenticationMethod.Password,
        };
        if (authentication == AuthenticationMethod.PrivateKey
            && string.IsNullOrWhiteSpace(PrivateKeyBox.Text))
        {
            ValidationText.Text = "私钥认证需要选择密钥文件。";
            return;
        }

        var tags = (TagsBox.Text ?? string.Empty)
            .Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var updated = _profile with
        {
            Name = (NameBox.Text ?? string.Empty).Trim(),
            Host = HostBox.Text.Trim(),
            Port = port,
            Username = UsernameBox.Text.Trim(),
            AuthenticationMethod = authentication,
            PrivateKeyPath = authentication == AuthenticationMethod.PrivateKey
                ? PrivateKeyBox.Text?.Trim()
                : null,
            Tags = tags,
            StartupCommand = string.IsNullOrWhiteSpace(StartupCommandBox.Text)
                ? null
                : StartupCommandBox.Text.Trim(),
            KeepAliveSeconds = keepAlive,
        };

        Close(new ProfileEditorResult(
            updated,
            SecretBox.Text,
            SaveProfileCheckBox.IsChecked == true,
            connect,
            RememberSessionCheckBox.IsChecked == true));
    }
}
