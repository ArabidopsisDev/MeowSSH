using Avalonia.Controls;
using Avalonia.Interactivity;
using MeowSSH.Core.Models;

namespace MeowSSH.App.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;

    public SettingsWindow()
        : this(new AppSettings())
    {
    }

    private SettingsWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        ThemeCombo.SelectedIndex = settings.Theme switch
        {
            ThemePreference.Light => 1,
            ThemePreference.Dark => 2,
            _ => 0,
        };
        ShowAppArtworkCheck.IsChecked = settings.ShowAppArtwork;
        AppArtworkOpacitySlider.Value = Math.Clamp(settings.AppArtworkOpacity, 0.25, 0.85);
        TerminalFontBox.Text = settings.TerminalFontFamily;
        TerminalFontSizeBox.Value = (decimal)settings.TerminalFontSize;
        ScrollbackLinesBox.Value = settings.TerminalScrollbackLines;
        ShowTerminalArtworkCheck.IsChecked = settings.ShowTerminalArtwork;
        TerminalArtworkOpacitySlider.Value = Math.Clamp(settings.TerminalArtworkOpacity, 0.015, 0.08);
        ConfirmCloseCheck.IsChecked = settings.ConfirmBeforeClosingConnectedSession;
    }

    public static Task<AppSettings?> ShowAsync(Window owner, AppSettings settings) =>
        new SettingsWindow(settings).ShowDialog<AppSettings?>(owner);

    private void SettingsNavigation_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (AppearancePanel is null || TerminalPanel is null || BehaviorPanel is null)
        {
            return;
        }

        AppearancePanel.IsVisible = SettingsNavigation.SelectedIndex == 0;
        TerminalPanel.IsVisible = SettingsNavigation.SelectedIndex == 1;
        BehaviorPanel.IsVisible = SettingsNavigation.SelectedIndex == 2;
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        ValidationText.Text = string.Empty;
        var fontFamily = TerminalFontBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(fontFamily))
        {
            ValidationText.Text = "请输入终端字体。";
            SettingsNavigation.SelectedIndex = 1;
            return;
        }

        var fontSize = (double)(TerminalFontSizeBox.Value ?? 14);
        var scrollback = (int)(ScrollbackLinesBox.Value ?? 10_000);
        if (fontSize is < 10 or > 24 || scrollback is < 500 or > 100_000)
        {
            ValidationText.Text = "终端字号或历史行数超出允许范围。";
            SettingsNavigation.SelectedIndex = 1;
            return;
        }

        Close(_settings with
        {
            Theme = ThemeCombo.SelectedIndex switch
            {
                1 => ThemePreference.Light,
                2 => ThemePreference.Dark,
                _ => ThemePreference.System,
            },
            ShowAppArtwork = ShowAppArtworkCheck.IsChecked == true,
            AppArtworkOpacity = AppArtworkOpacitySlider.Value,
            ShowTerminalArtwork = ShowTerminalArtworkCheck.IsChecked == true,
            TerminalArtworkOpacity = TerminalArtworkOpacitySlider.Value,
            TerminalFontFamily = fontFamily,
            TerminalFontSize = fontSize,
            TerminalScrollbackLines = scrollback,
            ConfirmBeforeClosingConnectedSession = ConfirmCloseCheck.IsChecked == true,
        });
    }
}
