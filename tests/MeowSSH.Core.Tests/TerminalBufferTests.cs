using System.Text;
using MeowSSH.Core.Terminal;

namespace MeowSSH.Core.Tests;

public sealed class TerminalBufferTests
{
    [Fact]
    public void Write_HandlesBasicTextAndControlCharacters()
    {
        var terminal = new TerminalBuffer(columns: 8, rows: 3);

        terminal.Write("cat\bX\r\nok");

        var snapshot = terminal.Snapshot();
        Assert.Equal("caX", LineText(snapshot, 0));
        Assert.Equal("ok", LineText(snapshot, 1));
        Assert.Equal(1, snapshot.CursorRow);
        Assert.Equal(2, snapshot.CursorColumn);
    }

    [Fact]
    public void Write_ParsesCsiAcrossMultipleChunks()
    {
        var terminal = new TerminalBuffer(columns: 6, rows: 3);

        terminal.Write("top");
        terminal.Write("\x1b[");
        terminal.Write("2;3H");
        terminal.Write("Z");

        var snapshot = terminal.Snapshot();
        Assert.Equal("top", LineText(snapshot, 0));
        Assert.Equal("  Z", LineText(snapshot, 1));
        Assert.Equal(1, snapshot.CursorRow);
        Assert.Equal(3, snapshot.CursorColumn);
    }

    [Fact]
    public void Write_AppliesIndexedAndTrueColorSgrStyles()
    {
        var terminal = new TerminalBuffer(columns: 8, rows: 2);

        terminal.Write("\x1b[1;31;44mA");
        terminal.Write("\x1b[38;5;201;48;2;1;2;3mB");
        terminal.Write("\x1b[0mC");

        var cells = terminal.Snapshot().Lines[0].Cells;

        Assert.True(cells[0].Style.Bold);
        Assert.Equal(TerminalColor.FromIndex(1), cells[0].Style.Foreground);
        Assert.Equal(TerminalColor.FromIndex(4), cells[0].Style.Background);

        Assert.True(cells[1].Style.Bold);
        Assert.Equal(TerminalColor.FromIndex(201), cells[1].Style.Foreground);
        Assert.Equal(TerminalColor.FromRgb(1, 2, 3), cells[1].Style.Background);

        Assert.Equal(TerminalStyle.Default, cells[2].Style);
    }

    [Fact]
    public void Write_MovesCursorAndErasesToEndOfLine()
    {
        var terminal = new TerminalBuffer(columns: 6, rows: 2);
        terminal.Write("abcdef");

        terminal.Write("\x1b[1;3H\x1b[KZ");

        var snapshot = terminal.Snapshot();
        Assert.Equal("abZ", LineText(snapshot, 0));
        Assert.Equal(0, snapshot.CursorRow);
        Assert.Equal(3, snapshot.CursorColumn);
    }

    [Fact]
    public void Write_TracksOscTitleAndPrivateModes()
    {
        var terminal = new TerminalBuffer();

        terminal.Write("\x1b]2;meow@server");
        terminal.Write("\x1b\\");
        terminal.Write("\x1b[?1h\x1b[?25l\x1b[?2004h");

        var enabled = terminal.Snapshot();
        Assert.Equal("meow@server", enabled.Title);
        Assert.True(enabled.ApplicationCursorKeys);
        Assert.False(enabled.CursorVisible);
        Assert.True(enabled.BracketedPasteMode);

        terminal.Write("\x1b[?1l\x1b[?25h\x1b[?2004l");

        var disabled = terminal.Snapshot();
        Assert.False(disabled.ApplicationCursorKeys);
        Assert.True(disabled.CursorVisible);
        Assert.False(disabled.BracketedPasteMode);
    }

    [Fact]
    public void AlternateScreen_RestoresNormalScreenWithoutAddingHistory()
    {
        var terminal = new TerminalBuffer(columns: 8, rows: 2);
        terminal.Write("normal");

        terminal.Write("\x1b[?1049h");
        terminal.Write("alternate\r\nscroll");

        var alternate = terminal.Snapshot(includeScrollback: true);
        Assert.True(alternate.IsAlternateScreen);
        Assert.Equal(0, alternate.ScrollbackLineCount);

        terminal.Write("\x1b[?1049l");

        var restored = terminal.Snapshot(includeScrollback: true);
        Assert.False(restored.IsAlternateScreen);
        Assert.Equal("normal", LineText(restored, 0));
        Assert.Equal(0, restored.ScrollbackLineCount);
    }

    [Fact]
    public void Write_StoresWideAndCombiningCharactersAsTerminalCells()
    {
        var terminal = new TerminalBuffer(columns: 8, rows: 2);

        terminal.Write("A猫e\u0301");

        var snapshot = terminal.Snapshot();
        var cells = snapshot.Lines[0].Cells;
        Assert.Equal("A", cells[0].Text);
        Assert.Equal("猫", cells[1].Text);
        Assert.Equal(2, cells[1].Width);
        Assert.True(cells[2].IsContinuation);
        Assert.Equal("e\u0301", cells[3].Text);
        Assert.Equal(4, snapshot.CursorColumn);
        Assert.Equal("A猫e\u0301", terminal.GetText().TrimEnd('\r', '\n'));
    }

    [Fact]
    public void Write_ReassemblesSurrogatePairAcrossCalls()
    {
        var terminal = new TerminalBuffer(columns: 6, rows: 2);
        const string paw = "🐾";

        terminal.Write(paw[..1]);
        terminal.Write(paw[1..]);

        var cells = terminal.Snapshot().Lines[0].Cells;
        Assert.Equal(paw, cells[0].Text);
        Assert.Equal(2, cells[0].Width);
        Assert.True(cells[1].IsContinuation);
    }

    [Fact]
    public void Resize_NormalizesWideCharacterAtNewRightEdge()
    {
        var terminal = new TerminalBuffer(columns: 4, rows: 2);
        terminal.Write("A猫B");

        terminal.Resize(columns: 2, rows: 2);

        var snapshot = terminal.Snapshot();
        Assert.Equal(2, snapshot.Columns);
        Assert.Equal("A猫", LineText(snapshot, 0));
        Assert.Equal(1, snapshot.Lines[0].Cells[1].Width);
        Assert.False(snapshot.Lines[0].Cells[1].IsContinuation);
        Assert.InRange(snapshot.CursorColumn, 0, 1);
    }

    [Fact]
    public void Resize_SendsRemovedRowsToScrollback()
    {
        var terminal = new TerminalBuffer(columns: 8, rows: 3, maxScrollbackLines: 10);
        terminal.Write("one\r\ntwo\r\nthree");

        terminal.Resize(columns: 8, rows: 2);

        var snapshot = terminal.Snapshot(includeScrollback: true);
        Assert.Equal(1, snapshot.ScrollbackLineCount);
        Assert.Equal("one", LineText(snapshot, 0));
        Assert.Equal("two", LineText(snapshot, 1));
        Assert.Equal("three", LineText(snapshot, 2));
    }

    [Fact]
    public void Scrollback_IsBoundedAndKeepsNewestHistory()
    {
        var terminal = new TerminalBuffer(columns: 8, rows: 2, maxScrollbackLines: 2);

        terminal.Write("l1\r\nl2\r\nl3\r\nl4\r\nl5");

        var snapshot = terminal.Snapshot(includeScrollback: true);
        Assert.Equal(2, snapshot.ScrollbackLineCount);
        Assert.Equal("l2", LineText(snapshot, 0));
        Assert.Equal("l3", LineText(snapshot, 1));
        Assert.Equal("l4", LineText(snapshot, 2));
        Assert.Equal("l5", LineText(snapshot, 3));
    }

    [Fact]
    public void SnapshotViewport_ReturnsOnlyVisibleRowsAtRequestedHistoryOffset()
    {
        var terminal = new TerminalBuffer(columns: 8, rows: 2, maxScrollbackLines: 10);
        terminal.Write("l1\r\nl2\r\nl3\r\nl4");

        var live = terminal.SnapshotViewport();
        var history = terminal.SnapshotViewport(scrollbackOffsetLines: 2);

        Assert.Equal(2, live.Lines.Count);
        Assert.Equal("l3", LineText(live, 0));
        Assert.Equal("l4", LineText(live, 1));
        Assert.Equal(2, history.Lines.Count);
        Assert.Equal("l1", LineText(history, 0));
        Assert.Equal("l2", LineText(history, 1));
        Assert.Equal(2, history.ScrollbackLineCount);
        Assert.True(history.CursorRow >= history.Rows);
    }

    [Fact]
    public void TerminalByteDecoder_PreservesSplitUtf8Sequence()
    {
        var terminal = new TerminalBuffer(columns: 8, rows: 2);
        var decoder = new TerminalByteDecoder(terminal, Encoding.UTF8);
        var bytes = Encoding.UTF8.GetBytes("猫");

        decoder.Write(bytes.AsSpan(0, 1));
        decoder.Write(bytes.AsSpan(1));
        decoder.Flush();

        Assert.Equal("猫", terminal.GetText().TrimEnd('\r', '\n'));
        Assert.Equal(2, terminal.Snapshot().Lines[0].Cells[0].Width);
    }

    private static string LineText(TerminalSnapshot snapshot, int lineIndex)
    {
        var builder = new StringBuilder();
        foreach (var cell in snapshot.Lines[lineIndex].Cells)
        {
            if (!cell.IsContinuation)
            {
                builder.Append(cell.Text);
            }
        }

        return builder.ToString().TrimEnd(' ');
    }
}
