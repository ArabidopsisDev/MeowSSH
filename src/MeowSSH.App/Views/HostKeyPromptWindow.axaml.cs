using Avalonia.Controls;
using Avalonia.Interactivity;
using MeowSSH.App.ViewModels;
using MeowSSH.Core.Models;

namespace MeowSSH.App.Views;

public partial class HostKeyPromptWindow : Window
{
    public HostKeyPromptWindow()
    {
        InitializeComponent();
    }

    public HostKeyPromptWindow(HostKeyPromptContext context)
        : this()
    {
        var key = context.PresentedKey;
        HeadingText.Text = context.IsChangedKey ? "警告：主机密钥已变化" : "首次连接到此服务器";
        DescriptionText.Text = $"服务器 {key.Host}:{key.Port} 提供了一个尚未信任的主机密钥。";
        FingerprintText.Text = key.FingerprintSha256;
        AlgorithmText.Text = $"算法：{key.KeyAlgorithm}";
        ChangedKeyWarning.IsVisible = context.IsChangedKey;
        OldFingerprintText.Text = context.ExistingKey is null
            ? string.Empty
            : $"旧指纹：{context.ExistingKey.FingerprintSha256}";

        if (context.IsChangedKey)
        {
            TrustOnceButton.IsVisible = false;
            TrustAndStoreButton.Content = "替换已保存密钥并继续";
            TrustAndStoreButton.Classes.Remove("primary");
            TrustAndStoreButton.Classes.Add("danger");
            RejectButton.Classes.Add("primary");
        }
    }

    public static Task<HostKeyDecision> ShowAsync(Window owner, HostKeyPromptContext context) =>
        new HostKeyPromptWindow(context).ShowDialog<HostKeyDecision>(owner);

    private void Reject_Click(object? sender, RoutedEventArgs e) => Close(HostKeyDecision.Reject);

    private void TrustOnce_Click(object? sender, RoutedEventArgs e) => Close(HostKeyDecision.TrustOnce);

    private void TrustAndStore_Click(object? sender, RoutedEventArgs e) => Close(HostKeyDecision.TrustAndStore);
}
