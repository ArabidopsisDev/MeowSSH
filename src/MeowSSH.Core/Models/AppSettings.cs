namespace MeowSSH.Core.Models;

public sealed record AppSettings
{
    public ThemePreference Theme { get; init; } = ThemePreference.System;

    public string Language { get; init; } = "zh-CN";

    public bool ShowAppArtwork { get; init; } = true;

    public string? AppBackgroundImagePath { get; init; }

    public double AppArtworkOpacity { get; init; } = 0.62;

    public bool ShowTerminalArtwork { get; init; } = true;

    public string? TerminalBackgroundImagePath { get; init; }

    public double TerminalArtworkOpacity { get; init; } = 0.045;

    public string TerminalFontFamily { get; init; } = "Cascadia Mono";

    public double TerminalFontSize { get; init; } = 14;

    public int TerminalScrollbackLines { get; init; } = 10_000;

    public bool ConfirmBeforeClosingConnectedSession { get; init; } = true;

    public bool RestorePreviousWorkspace { get; init; }
}
