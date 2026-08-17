namespace MeowSSH.Core.Terminal;

public enum TerminalColorKind
{
    Default,
    Indexed,
    Rgb
}

/// <summary>
/// A terminal color. Indexed colors use the standard xterm 0-255 palette.
/// </summary>
public readonly record struct TerminalColor
{
    private TerminalColor(TerminalColorKind kind, byte index, byte red, byte green, byte blue)
    {
        Kind = kind;
        Index = index;
        Red = red;
        Green = green;
        Blue = blue;
    }

    public TerminalColorKind Kind { get; }

    public byte Index { get; }

    public byte Red { get; }

    public byte Green { get; }

    public byte Blue { get; }

    public static TerminalColor Default { get; } = new(TerminalColorKind.Default, 0, 0, 0, 0);

    public static TerminalColor FromIndex(byte index) =>
        new(TerminalColorKind.Indexed, index, 0, 0, 0);

    public static TerminalColor FromRgb(byte red, byte green, byte blue) =>
        new(TerminalColorKind.Rgb, 0, red, green, blue);
}

public readonly record struct TerminalStyle(
    TerminalColor Foreground,
    TerminalColor Background,
    bool Bold = false,
    bool Dim = false,
    bool Italic = false,
    bool Underline = false,
    bool Blink = false,
    bool Inverse = false,
    bool Hidden = false,
    bool Strikethrough = false)
{
    public static TerminalStyle Default { get; } = new(
        TerminalColor.Default,
        TerminalColor.Default);
}

/// <summary>
/// One terminal grid cell. A width-two grapheme is followed by a continuation cell.
/// </summary>
public readonly record struct TerminalCell(
    string Text,
    TerminalStyle Style,
    int Width = 1,
    bool IsContinuation = false)
{
    public static TerminalCell Blank(TerminalStyle style) => new(" ", style);
}

public sealed record TerminalLineSnapshot(
    IReadOnlyList<TerminalCell> Cells,
    bool IsWrapped);

/// <summary>
/// A zero-based search range in the combined scrollback and active screen. Cell
/// columns use an exclusive end, so wide graphemes naturally span two columns.
/// </summary>
public readonly record struct TerminalSearchMatch(
    int AbsoluteLine,
    int StartColumn,
    int EndColumn)
{
    public int CellLength => Math.Max(0, EndColumn - StartColumn);
}

/// <summary>
/// Search results tied to a terminal revision. Absolute line zero is the oldest
/// retained scrollback row; screen rows follow the retained history.
/// </summary>
public sealed record TerminalSearchResult(
    string Query,
    bool CaseSensitive,
    IReadOnlyList<TerminalSearchMatch> Matches,
    bool IsTruncated,
    int ScrollbackLineCount,
    int ScreenLineCount,
    long Revision);

/// <summary>
/// Immutable copy of terminal state. CursorRow is relative to the visible screen,
/// while Lines optionally starts with ScrollbackLineCount history rows.
/// </summary>
public sealed record TerminalSnapshot(
    int Columns,
    int Rows,
    IReadOnlyList<TerminalLineSnapshot> Lines,
    int ScrollbackLineCount,
    int CursorRow,
    int CursorColumn,
    bool CursorVisible,
    bool IsAlternateScreen,
    bool ApplicationCursorKeys,
    bool BracketedPasteMode,
    string Title,
    long Revision);
