using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MeowSSH.App.Views;

public partial class ConfirmationWindow : Window
{
    public ConfirmationWindow()
    {
        InitializeComponent();
    }

    private ConfirmationWindow(
        string title,
        string heading,
        string detail,
        string confirmText,
        bool isDestructive)
        : this()
    {
        Title = title;
        HeadingText.Text = heading;
        MessageText.Text = detail;
        DetailText.Text = isDestructive
            ? "此操作无法在应用内撤销。"
            : "终端标签和当前输出将一并关闭。";
        ConfirmButton.Content = confirmText;
        ConfirmButton.Classes.Set("primary", !isDestructive);
        ConfirmButton.Classes.Set("danger", isDestructive);
    }

    public static Task<bool> ShowAsync(
        Window owner,
        string title,
        string heading,
        string detail,
        string confirmText,
        bool isDestructive) =>
        new ConfirmationWindow(title, heading, detail, confirmText, isDestructive)
            .ShowDialog<bool>(owner);

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm_Click(object? sender, RoutedEventArgs e) => Close(true);
}
