using System.Globalization;
using System.Text;

namespace MeowSSH.Core.Terminal;

/// <summary>
/// Thread-safe, incremental VT-style terminal buffer. Input may be split at any
/// byte-decoder or escape-sequence boundary. The class deliberately has no UI or
/// transport dependency.
/// </summary>
public sealed class TerminalBuffer
{
    private const int MaximumCsiLength = 256;
    private const int MaximumOscLength = 4096;
    private const int MaximumDimension = 4096;
    private const int DefaultMaximumSearchResults = 1_000;
    private const int MaximumSearchResults = 10_000;

    private readonly object _gate = new();
    private readonly Queue<TerminalLine> _scrollback = new();
    private readonly StringBuilder _sequence = new();
    private readonly int _maxScrollbackLines;

    private List<TerminalLine> _screen;
    private SavedScreen? _normalScreen;
    private ParseState _parseState;
    private TerminalStyle _style = TerminalStyle.Default;
    private int _columns;
    private int _rows;
    private int _cursorRow;
    private int _cursorColumn;
    private int _savedCursorRow;
    private int _savedCursorColumn;
    private int _scrollTop;
    private int _scrollBottom;
    private char? _pendingHighSurrogate;
    private bool _wrapPending;
    private bool _autoWrap = true;
    private bool _cursorVisible = true;
    private bool _applicationCursorKeys;
    private bool _bracketedPasteMode;
    private bool _isAlternateScreen;
    private string _title = string.Empty;
    private long _revision;

    public TerminalBuffer(int columns = 80, int rows = 24, int maxScrollbackLines = 10_000)
    {
        ValidateDimensions(columns, rows);

        if (maxScrollbackLines < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxScrollbackLines));
        }

        _columns = columns;
        _rows = rows;
        _maxScrollbackLines = maxScrollbackLines;
        _scrollBottom = rows - 1;
        _screen = CreateScreen(columns, rows);
    }

    public int Columns
    {
        get
        {
            lock (_gate)
            {
                return _columns;
            }
        }
    }

    public int Rows
    {
        get
        {
            lock (_gate)
            {
                return _rows;
            }
        }
    }

    public int ScrollbackLineCount
    {
        get
        {
            lock (_gate)
            {
                return _scrollback.Count;
            }
        }
    }

    public long Revision
    {
        get
        {
            lock (_gate)
            {
                return _revision;
            }
        }
    }

    public void Write(string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Write(text.AsSpan());
        }
    }

    public void Write(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return;
        }

        lock (_gate)
        {
            foreach (var character in text)
            {
                ProcessCharacter(character);
            }

            _revision++;
        }
    }

    public void Resize(int columns, int rows)
    {
        ValidateDimensions(columns, rows);

        lock (_gate)
        {
            if (columns == _columns && rows == _rows)
            {
                return;
            }

            ResizeScreen(_screen, columns, rows, ref _cursorRow, ref _cursorColumn, addRemovedToHistory: true);

            if (_normalScreen is not null)
            {
                var normalRow = _normalScreen.CursorRow;
                var normalColumn = _normalScreen.CursorColumn;
                ResizeScreen(
                    _normalScreen.Lines,
                    columns,
                    rows,
                    ref normalRow,
                    ref normalColumn,
                    addRemovedToHistory: false);
                _normalScreen.CursorRow = normalRow;
                _normalScreen.CursorColumn = normalColumn;
            }

            _columns = columns;
            _rows = rows;
            _scrollTop = 0;
            _scrollBottom = rows - 1;
            _wrapPending = false;
            _revision++;
        }
    }

    public void Clear(bool clearScrollback = false)
    {
        lock (_gate)
        {
            _screen = CreateScreen(_columns, _rows);
            _cursorRow = 0;
            _cursorColumn = 0;
            _wrapPending = false;

            if (clearScrollback)
            {
                _scrollback.Clear();
            }

            _revision++;
        }
    }

    public TerminalSnapshot Snapshot(bool includeScrollback = false)
    {
        lock (_gate)
        {
            var historyCount = includeScrollback ? _scrollback.Count : 0;
            var lines = new List<TerminalLineSnapshot>(historyCount + _screen.Count);

            if (includeScrollback)
            {
                foreach (var line in _scrollback)
                {
                    lines.Add(line.Snapshot());
                }
            }

            foreach (var line in _screen)
            {
                lines.Add(line.Snapshot());
            }

            return new TerminalSnapshot(
                _columns,
                _rows,
                lines,
                historyCount,
                _cursorRow,
                _cursorColumn,
                _cursorVisible,
                _isAlternateScreen,
                _applicationCursorKeys,
                _bracketedPasteMode,
                _title,
                _revision);
        }
    }

    /// <summary>
    /// Creates a rows-sized snapshot positioned a number of lines above the live
    /// screen. Unlike <see cref="Snapshot(bool)"/>, this never clones the complete
    /// scrollback buffer, so UI polling remains bounded when history is large.
    /// CursorRow in the returned snapshot is relative to its Lines collection and
    /// may be outside the visible range while viewing history.
    /// </summary>
    public TerminalSnapshot SnapshotViewport(int scrollbackOffsetLines = 0)
    {
        lock (_gate)
        {
            var historyCount = _scrollback.Count;
            var effectiveOffset = _isAlternateScreen
                ? 0
                : Math.Clamp(scrollbackOffsetLines, 0, historyCount);
            var startLine = historyCount - effectiveOffset;
            var endLine = startLine + _rows;
            var lines = new List<TerminalLineSnapshot>(_rows);
            var lineIndex = 0;

            foreach (var line in _scrollback)
            {
                if (lineIndex >= startLine && lineIndex < endLine)
                {
                    lines.Add(line.Snapshot());
                }

                lineIndex++;
                if (lineIndex >= endLine)
                {
                    break;
                }
            }

            if (lineIndex < endLine)
            {
                foreach (var line in _screen)
                {
                    if (lineIndex >= startLine && lineIndex < endLine)
                    {
                        lines.Add(line.Snapshot());
                    }

                    lineIndex++;
                    if (lineIndex >= endLine)
                    {
                        break;
                    }
                }
            }

            var cursorRow = historyCount + _cursorRow - startLine;
            return new TerminalSnapshot(
                _columns,
                _rows,
                lines,
                historyCount,
                cursorRow,
                _cursorColumn,
                _cursorVisible,
                _isAlternateScreen,
                _applicationCursorKeys,
                _bracketedPasteMode,
                _title,
                _revision);
        }
    }

    public string GetText(bool includeScrollback = true, bool trimTrailingSpaces = true)
    {
        lock (_gate)
        {
            var builder = new StringBuilder();

            if (includeScrollback)
            {
                foreach (var line in _scrollback)
                {
                    AppendLine(builder, line, trimTrailingSpaces);
                }
            }

            for (var index = 0; index < _screen.Count; index++)
            {
                AppendLine(builder, _screen[index], trimTrailingSpaces);
                if (index == _screen.Count - 1 && !_screen[index].IsWrapped)
                {
                    builder.Length = Math.Max(0, builder.Length - Environment.NewLine.Length);
                }
            }

            return builder.ToString();
        }
    }

    /// <summary>
    /// Searches retained scrollback and the active screen without cloning terminal
    /// history. Matches never cross a terminal row. Coordinates are cell-based,
    /// not UTF-16 offsets, so wide and combining graphemes remain addressable.
    /// </summary>
    public TerminalSearchResult Search(
        string? query,
        bool caseSensitive = false,
        int maxResults = DefaultMaximumSearchResults)
    {
        if (maxResults is < 1 or > MaximumSearchResults)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxResults),
                $"Search results must be limited to 1-{MaximumSearchResults} matches.");
        }

        lock (_gate)
        {
            var normalizedQuery = query ?? string.Empty;
            if (normalizedQuery.Length == 0)
            {
                return new TerminalSearchResult(
                    normalizedQuery,
                    caseSensitive,
                    Array.Empty<TerminalSearchMatch>(),
                    IsTruncated: false,
                    _scrollback.Count,
                    _screen.Count,
                    _revision);
            }

            var matches = new List<TerminalSearchMatch>(Math.Min(maxResults, 64));
            var comparison = caseSensitive
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase;
            var lineText = new StringBuilder(_columns);
            var startColumns = new List<int>(_columns);
            var endColumns = new List<int>(_columns);
            var absoluteLine = 0;

            foreach (var line in _scrollback)
            {
                if (SearchLine(
                        line,
                        absoluteLine++,
                        normalizedQuery,
                        comparison,
                        maxResults,
                        matches,
                        lineText,
                        startColumns,
                        endColumns))
                {
                    return CreateSearchResult(normalizedQuery, caseSensitive, matches, isTruncated: true);
                }
            }

            foreach (var line in _screen)
            {
                if (SearchLine(
                        line,
                        absoluteLine++,
                        normalizedQuery,
                        comparison,
                        maxResults,
                        matches,
                        lineText,
                        startColumns,
                        endColumns))
                {
                    return CreateSearchResult(normalizedQuery, caseSensitive, matches, isTruncated: true);
                }
            }

            return CreateSearchResult(normalizedQuery, caseSensitive, matches, isTruncated: false);
        }
    }

    private TerminalSearchResult CreateSearchResult(
        string query,
        bool caseSensitive,
        IReadOnlyList<TerminalSearchMatch> matches,
        bool isTruncated) =>
        new(
            query,
            caseSensitive,
            matches.ToArray(),
            isTruncated,
            _scrollback.Count,
            _screen.Count,
            _revision);

    private static bool SearchLine(
        TerminalLine line,
        int absoluteLine,
        string query,
        StringComparison comparison,
        int maxResults,
        ICollection<TerminalSearchMatch> matches,
        StringBuilder text,
        List<int> startColumns,
        List<int> endColumns)
    {
        text.Clear();
        startColumns.Clear();
        endColumns.Clear();

        for (var column = 0; column < line.Cells.Length; column++)
        {
            var cell = line.Cells[column];
            if (cell.IsContinuation || string.IsNullOrEmpty(cell.Text))
            {
                continue;
            }

            var endColumn = Math.Min(
                line.Cells.Length,
                column + Math.Max(1, cell.Width));
            text.Append(cell.Text);
            for (var character = 0; character < cell.Text.Length; character++)
            {
                startColumns.Add(column);
                endColumns.Add(endColumn);
            }
        }

        if (query.Length > text.Length)
        {
            return false;
        }

        var lineText = text.ToString();
        var searchStart = 0;
        while (searchStart <= lineText.Length - query.Length)
        {
            var characterIndex = lineText.IndexOf(query, searchStart, comparison);
            if (characterIndex < 0)
            {
                break;
            }

            if (matches.Count >= maxResults)
            {
                return true;
            }

            var lastCharacterIndex = characterIndex + query.Length - 1;
            matches.Add(new TerminalSearchMatch(
                absoluteLine,
                startColumns[characterIndex],
                endColumns[lastCharacterIndex]));
            searchStart = characterIndex + 1;
        }

        return false;
    }

    private static void ValidateDimensions(int columns, int rows)
    {
        if (columns is < 1 or > MaximumDimension)
        {
            throw new ArgumentOutOfRangeException(nameof(columns));
        }

        if (rows is < 1 or > MaximumDimension)
        {
            throw new ArgumentOutOfRangeException(nameof(rows));
        }
    }

    private static List<TerminalLine> CreateScreen(int columns, int rows)
    {
        var lines = new List<TerminalLine>(rows);
        for (var index = 0; index < rows; index++)
        {
            lines.Add(new TerminalLine(columns, TerminalStyle.Default));
        }

        return lines;
    }

    private void ProcessCharacter(char character)
    {
        if (character == '\x1b' && _parseState is not ParseState.Osc and not ParseState.OscEscape)
        {
            FlushIncompleteSurrogate();
            _parseState = ParseState.Escape;
            _sequence.Clear();
            return;
        }

        switch (_parseState)
        {
            case ParseState.Ground:
                ProcessGround(character);
                break;
            case ParseState.Escape:
                ProcessEscape(character);
                break;
            case ParseState.EscapeCharacterSet:
                _parseState = ParseState.Ground;
                break;
            case ParseState.Csi:
                ProcessCsi(character);
                break;
            case ParseState.IgnoreCsi:
                if (character is >= '\x40' and <= '\x7e')
                {
                    _parseState = ParseState.Ground;
                }
                break;
            case ParseState.Osc:
                ProcessOsc(character);
                break;
            case ParseState.OscEscape:
                ProcessOscEscape(character);
                break;
        }
    }

    private void ProcessGround(char character)
    {
        switch (character)
        {
            case '\0':
            case '\x0e':
            case '\x0f':
                FlushIncompleteSurrogate();
                return;
            case '\a':
                FlushIncompleteSurrogate();
                return;
            case '\b':
                FlushIncompleteSurrogate();
                _cursorColumn = Math.Max(0, _cursorColumn - 1);
                _wrapPending = false;
                return;
            case '\t':
                FlushIncompleteSurrogate();
                _cursorColumn = Math.Min(_columns - 1, ((_cursorColumn / 8) + 1) * 8);
                _wrapPending = false;
                return;
            case '\n':
            case '\v':
            case '\f':
                FlushIncompleteSurrogate();
                Index();
                _wrapPending = false;
                return;
            case '\r':
                FlushIncompleteSurrogate();
                _cursorColumn = 0;
                _wrapPending = false;
                return;
            case '\x7f':
                FlushIncompleteSurrogate();
                return;
            case '\u009b':
                FlushIncompleteSurrogate();
                _parseState = ParseState.Csi;
                _sequence.Clear();
                return;
            case '\u009d':
                FlushIncompleteSurrogate();
                _parseState = ParseState.Osc;
                _sequence.Clear();
                return;
        }

        if (char.IsControl(character))
        {
            FlushIncompleteSurrogate();
            return;
        }

        if (_pendingHighSurrogate is { } high)
        {
            _pendingHighSurrogate = null;
            if (char.IsLowSurrogate(character))
            {
                var rune = new Rune(high, character);
                PutGrapheme(rune.ToString(), GetCellWidth(rune));
                return;
            }

            PutGrapheme("\ufffd", 1);
        }

        if (char.IsHighSurrogate(character))
        {
            _pendingHighSurrogate = character;
            return;
        }

        if (char.IsLowSurrogate(character))
        {
            PutGrapheme("\ufffd", 1);
            return;
        }

        var singleRune = new Rune(character);
        PutGrapheme(singleRune.ToString(), GetCellWidth(singleRune));
    }

    private void ProcessEscape(char character)
    {
        _parseState = ParseState.Ground;

        switch (character)
        {
            case '[':
                _sequence.Clear();
                _parseState = ParseState.Csi;
                break;
            case ']':
                _sequence.Clear();
                _parseState = ParseState.Osc;
                break;
            case '(':
            case ')':
            case '*':
            case '+':
            case '-':
            case '.':
            case '/':
                _parseState = ParseState.EscapeCharacterSet;
                break;
            case '7':
                SaveCursor();
                break;
            case '8':
                RestoreCursor();
                break;
            case 'D':
                Index();
                break;
            case 'M':
                ReverseIndex();
                break;
            case 'E':
                _cursorColumn = 0;
                Index();
                break;
            case 'c':
                ResetTerminal();
                break;
        }
    }

    private void ProcessCsi(char character)
    {
        if (character is >= '\x40' and <= '\x7e')
        {
            ExecuteCsi(character, _sequence.ToString());
            _sequence.Clear();
            _parseState = ParseState.Ground;
            return;
        }

        if (character is >= '\x20' and <= '\x3f')
        {
            if (_sequence.Length >= MaximumCsiLength)
            {
                _sequence.Clear();
                _parseState = ParseState.IgnoreCsi;
            }
            else
            {
                _sequence.Append(character);
            }
            return;
        }

        if (character is '\x18' or '\x1a')
        {
            _sequence.Clear();
            _parseState = ParseState.Ground;
        }
    }

    private void ProcessOsc(char character)
    {
        if (character == '\a')
        {
            FinishOsc();
            return;
        }

        if (character == '\x1b')
        {
            _parseState = ParseState.OscEscape;
            return;
        }

        if (_sequence.Length < MaximumOscLength)
        {
            _sequence.Append(character);
        }
    }

    private void ProcessOscEscape(char character)
    {
        if (character == '\\')
        {
            FinishOsc();
            return;
        }

        if (_sequence.Length < MaximumOscLength - 1)
        {
            _sequence.Append('\x1b');
            _sequence.Append(character);
        }

        _parseState = ParseState.Osc;
    }

    private void FinishOsc()
    {
        var content = _sequence.ToString();
        _sequence.Clear();
        _parseState = ParseState.Ground;

        var separator = content.IndexOf(';');
        if (separator <= 0)
        {
            return;
        }

        var command = content[..separator];
        if (command is "0" or "1" or "2")
        {
            _title = content[(separator + 1)..];
            if (_title.Length > 512)
            {
                _title = _title[..512];
            }
        }
    }

    private void ExecuteCsi(char final, string body)
    {
        var privateMode = body.Length > 0 && body[0] == '?';
        if (privateMode || (body.Length > 0 && body[0] == '>'))
        {
            body = body[1..];
        }

        var intermediateIndex = body.IndexOfAny(
            new[] { ' ', '!', '"', '#', '$', '%', '&', '\'', '(', ')', '*', '+', ',', '-', '.', '/' });
        if (intermediateIndex >= 0)
        {
            body = body[..intermediateIndex];
        }

        var parameters = ParseParameters(body);
        var first = Parameter(parameters, 0, 1);

        switch (final)
        {
            case 'A':
                MoveCursorRelative(-first, 0);
                break;
            case 'B':
                MoveCursorRelative(first, 0);
                break;
            case 'C':
            case 'a':
                MoveCursorRelative(0, first);
                break;
            case 'D':
                MoveCursorRelative(0, -first);
                break;
            case 'E':
                MoveCursorRelative(first, 0);
                _cursorColumn = 0;
                break;
            case 'F':
                MoveCursorRelative(-first, 0);
                _cursorColumn = 0;
                break;
            case 'G':
            case '`':
                _cursorColumn = Math.Clamp(first - 1, 0, _columns - 1);
                _wrapPending = false;
                break;
            case 'd':
                _cursorRow = Math.Clamp(first - 1, 0, _rows - 1);
                _wrapPending = false;
                break;
            case 'H':
            case 'f':
                _cursorRow = Math.Clamp(Parameter(parameters, 0, 1) - 1, 0, _rows - 1);
                _cursorColumn = Math.Clamp(Parameter(parameters, 1, 1) - 1, 0, _columns - 1);
                _wrapPending = false;
                break;
            case 'J':
                EraseDisplay(Parameter(parameters, 0, 0));
                break;
            case 'K':
                EraseLine(Parameter(parameters, 0, 0));
                break;
            case '@':
                InsertCharacters(first);
                break;
            case 'P':
                DeleteCharacters(first);
                break;
            case 'X':
                EraseCharacters(first);
                break;
            case 'L':
                InsertLines(first);
                break;
            case 'M':
                DeleteLines(first);
                break;
            case 'S':
                ScrollUp(_scrollTop, _scrollBottom, first);
                break;
            case 'T':
                ScrollDown(_scrollTop, _scrollBottom, first);
                break;
            case 'm':
                ApplySgr(parameters);
                break;
            case 's':
                SaveCursor();
                break;
            case 'u':
                RestoreCursor();
                break;
            case 'r' when !privateMode:
                SetScrollRegion(parameters);
                break;
            case 'h' when privateMode:
                SetPrivateModes(parameters, enabled: true);
                break;
            case 'l' when privateMode:
                SetPrivateModes(parameters, enabled: false);
                break;
        }
    }

    private static int[] ParseParameters(string body)
    {
        if (string.IsNullOrEmpty(body))
        {
            return Array.Empty<int>();
        }

        var pieces = body.Split(';');
        var count = Math.Min(pieces.Length, 32);
        var result = new int[count];

        for (var index = 0; index < count; index++)
        {
            var piece = pieces[index];
            var colon = piece.IndexOf(':');
            if (colon >= 0)
            {
                piece = piece[..colon];
            }

            result[index] = int.TryParse(piece, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                ? Math.Max(0, value)
                : 0;
        }

        return result;
    }

    private static int Parameter(IReadOnlyList<int> parameters, int index, int defaultValue)
    {
        if (index >= parameters.Count || parameters[index] == 0)
        {
            return defaultValue;
        }

        return parameters[index];
    }

    private void PutGrapheme(string text, int width)
    {
        if (width == 0)
        {
            AppendCombiningCharacter(text);
            return;
        }

        width = Math.Min(width, _columns < 2 ? 1 : 2);

        if (_wrapPending)
        {
            if (_autoWrap)
            {
                _screen[_cursorRow].IsWrapped = true;
                _cursorColumn = 0;
                Index();
            }

            _wrapPending = false;
        }

        if (width == 2 && _cursorColumn == _columns - 1)
        {
            if (_autoWrap)
            {
                _screen[_cursorRow].IsWrapped = true;
                _cursorColumn = 0;
                Index();
            }
            else
            {
                width = 1;
            }
        }

        ClearWideCellAt(_screen[_cursorRow], _cursorColumn);
        _screen[_cursorRow].Cells[_cursorColumn] = new TerminalCell(text, _style, width);

        if (width == 2 && _cursorColumn + 1 < _columns)
        {
            ClearWideCellAt(_screen[_cursorRow], _cursorColumn + 1);
            _screen[_cursorRow].Cells[_cursorColumn + 1] = new TerminalCell(string.Empty, _style, 0, true);
        }

        var nextColumn = _cursorColumn + width;
        if (nextColumn >= _columns)
        {
            _cursorColumn = _columns - 1;
            _wrapPending = _autoWrap;
        }
        else
        {
            _cursorColumn = nextColumn;
        }
    }

    private void AppendCombiningCharacter(string text)
    {
        var column = _cursorColumn;
        var row = _cursorRow;

        if (_wrapPending || column > 0)
        {
            column = _wrapPending ? column : column - 1;
        }
        else if (row > 0)
        {
            row--;
            column = _columns - 1;
        }
        else
        {
            return;
        }

        if (_screen[row].Cells[column].IsContinuation && column > 0)
        {
            column--;
        }

        var cell = _screen[row].Cells[column];
        if (!cell.IsContinuation)
        {
            _screen[row].Cells[column] = cell with { Text = cell.Text + text };
        }
    }

    private void FlushIncompleteSurrogate()
    {
        if (_pendingHighSurrogate is null)
        {
            return;
        }

        _pendingHighSurrogate = null;
        PutGrapheme("\ufffd", 1);
    }

    private void Index()
    {
        if (_cursorRow == _scrollBottom)
        {
            ScrollUp(_scrollTop, _scrollBottom, 1);
        }
        else
        {
            _cursorRow = Math.Min(_rows - 1, _cursorRow + 1);
        }
    }

    private void ReverseIndex()
    {
        if (_cursorRow == _scrollTop)
        {
            ScrollDown(_scrollTop, _scrollBottom, 1);
        }
        else
        {
            _cursorRow = Math.Max(0, _cursorRow - 1);
        }

        _wrapPending = false;
    }

    private void ScrollUp(int top, int bottom, int count)
    {
        if (top < 0 || bottom >= _screen.Count || top > bottom)
        {
            return;
        }

        count = Math.Clamp(count, 1, bottom - top + 1);
        for (var index = 0; index < count; index++)
        {
            var removed = _screen[top];
            _screen.RemoveAt(top);
            _screen.Insert(bottom, new TerminalLine(_columns, _style));

            if (!_isAlternateScreen && top == 0 && bottom == _rows - 1)
            {
                AddToScrollback(removed);
            }
        }
    }

    private void ScrollDown(int top, int bottom, int count)
    {
        if (top < 0 || bottom >= _screen.Count || top > bottom)
        {
            return;
        }

        count = Math.Clamp(count, 1, bottom - top + 1);
        for (var index = 0; index < count; index++)
        {
            _screen.RemoveAt(bottom);
            _screen.Insert(top, new TerminalLine(_columns, _style));
        }
    }

    private void AddToScrollback(TerminalLine line)
    {
        if (_maxScrollbackLines == 0)
        {
            return;
        }

        _scrollback.Enqueue(line);
        while (_scrollback.Count > _maxScrollbackLines)
        {
            _scrollback.Dequeue();
        }
    }

    private void EraseDisplay(int mode)
    {
        switch (mode)
        {
            case 0:
                EraseLineRange(_screen[_cursorRow], _cursorColumn, _columns - 1);
                for (var row = _cursorRow + 1; row < _rows; row++)
                {
                    EraseLineRange(_screen[row], 0, _columns - 1);
                }
                break;
            case 1:
                for (var row = 0; row < _cursorRow; row++)
                {
                    EraseLineRange(_screen[row], 0, _columns - 1);
                }
                EraseLineRange(_screen[_cursorRow], 0, _cursorColumn);
                break;
            case 2:
                foreach (var line in _screen)
                {
                    EraseLineRange(line, 0, _columns - 1);
                }
                break;
            case 3:
                _scrollback.Clear();
                break;
        }

        _wrapPending = false;
    }

    private void EraseLine(int mode)
    {
        switch (mode)
        {
            case 0:
                EraseLineRange(_screen[_cursorRow], _cursorColumn, _columns - 1);
                break;
            case 1:
                EraseLineRange(_screen[_cursorRow], 0, _cursorColumn);
                break;
            case 2:
                EraseLineRange(_screen[_cursorRow], 0, _columns - 1);
                break;
        }

        _wrapPending = false;
    }

    private void EraseCharacters(int count)
    {
        var last = Math.Min(_columns - 1, _cursorColumn + Math.Max(1, count) - 1);
        EraseLineRange(_screen[_cursorRow], _cursorColumn, last);
        _wrapPending = false;
    }

    private void EraseLineRange(TerminalLine line, int first, int last)
    {
        first = Math.Clamp(first, 0, _columns - 1);
        last = Math.Clamp(last, 0, _columns - 1);
        if (last < first)
        {
            return;
        }

        if (line.Cells[first].IsContinuation && first > 0)
        {
            first--;
        }

        if (line.Cells[last].Width == 2 && last + 1 < _columns)
        {
            last++;
        }

        for (var column = first; column <= last; column++)
        {
            line.Cells[column] = TerminalCell.Blank(_style);
        }

        line.IsWrapped = false;
    }

    private void InsertCharacters(int count)
    {
        count = Math.Clamp(count, 1, _columns - _cursorColumn);
        var line = _screen[_cursorRow];
        Array.Copy(
            line.Cells,
            _cursorColumn,
            line.Cells,
            _cursorColumn + count,
            _columns - _cursorColumn - count);

        for (var column = _cursorColumn; column < _cursorColumn + count; column++)
        {
            line.Cells[column] = TerminalCell.Blank(_style);
        }

        NormalizeWideCells(line);
        _wrapPending = false;
    }

    private void DeleteCharacters(int count)
    {
        count = Math.Clamp(count, 1, _columns - _cursorColumn);
        var line = _screen[_cursorRow];
        Array.Copy(
            line.Cells,
            _cursorColumn + count,
            line.Cells,
            _cursorColumn,
            _columns - _cursorColumn - count);

        for (var column = _columns - count; column < _columns; column++)
        {
            line.Cells[column] = TerminalCell.Blank(_style);
        }

        NormalizeWideCells(line);
        _wrapPending = false;
    }

    private void InsertLines(int count)
    {
        if (_cursorRow < _scrollTop || _cursorRow > _scrollBottom)
        {
            return;
        }

        count = Math.Clamp(count, 1, _scrollBottom - _cursorRow + 1);
        for (var index = 0; index < count; index++)
        {
            _screen.RemoveAt(_scrollBottom);
            _screen.Insert(_cursorRow, new TerminalLine(_columns, _style));
        }

        _wrapPending = false;
    }

    private void DeleteLines(int count)
    {
        if (_cursorRow < _scrollTop || _cursorRow > _scrollBottom)
        {
            return;
        }

        count = Math.Clamp(count, 1, _scrollBottom - _cursorRow + 1);
        for (var index = 0; index < count; index++)
        {
            _screen.RemoveAt(_cursorRow);
            _screen.Insert(_scrollBottom, new TerminalLine(_columns, _style));
        }

        _wrapPending = false;
    }

    private void ApplySgr(IReadOnlyList<int> parameters)
    {
        if (parameters.Count == 0)
        {
            _style = TerminalStyle.Default;
            return;
        }

        for (var index = 0; index < parameters.Count; index++)
        {
            var value = parameters[index];
            switch (value)
            {
                case 0:
                    _style = TerminalStyle.Default;
                    break;
                case 1:
                    _style = _style with { Bold = true };
                    break;
                case 2:
                    _style = _style with { Dim = true };
                    break;
                case 3:
                    _style = _style with { Italic = true };
                    break;
                case 4:
                    _style = _style with { Underline = true };
                    break;
                case 5:
                    _style = _style with { Blink = true };
                    break;
                case 7:
                    _style = _style with { Inverse = true };
                    break;
                case 8:
                    _style = _style with { Hidden = true };
                    break;
                case 9:
                    _style = _style with { Strikethrough = true };
                    break;
                case 22:
                    _style = _style with { Bold = false, Dim = false };
                    break;
                case 23:
                    _style = _style with { Italic = false };
                    break;
                case 24:
                    _style = _style with { Underline = false };
                    break;
                case 25:
                    _style = _style with { Blink = false };
                    break;
                case 27:
                    _style = _style with { Inverse = false };
                    break;
                case 28:
                    _style = _style with { Hidden = false };
                    break;
                case 29:
                    _style = _style with { Strikethrough = false };
                    break;
                case >= 30 and <= 37:
                    _style = _style with { Foreground = TerminalColor.FromIndex((byte)(value - 30)) };
                    break;
                case 39:
                    _style = _style with { Foreground = TerminalColor.Default };
                    break;
                case >= 40 and <= 47:
                    _style = _style with { Background = TerminalColor.FromIndex((byte)(value - 40)) };
                    break;
                case 49:
                    _style = _style with { Background = TerminalColor.Default };
                    break;
                case >= 90 and <= 97:
                    _style = _style with { Foreground = TerminalColor.FromIndex((byte)(value - 90 + 8)) };
                    break;
                case >= 100 and <= 107:
                    _style = _style with { Background = TerminalColor.FromIndex((byte)(value - 100 + 8)) };
                    break;
                case 38:
                case 48:
                    index = ApplyExtendedColor(parameters, index, foreground: value == 38);
                    break;
            }
        }
    }

    private int ApplyExtendedColor(IReadOnlyList<int> parameters, int index, bool foreground)
    {
        if (index + 2 < parameters.Count && parameters[index + 1] == 5)
        {
            var color = TerminalColor.FromIndex((byte)Math.Clamp(parameters[index + 2], 0, 255));
            _style = foreground
                ? _style with { Foreground = color }
                : _style with { Background = color };
            return index + 2;
        }

        if (index + 4 < parameters.Count && parameters[index + 1] == 2)
        {
            var color = TerminalColor.FromRgb(
                (byte)Math.Clamp(parameters[index + 2], 0, 255),
                (byte)Math.Clamp(parameters[index + 3], 0, 255),
                (byte)Math.Clamp(parameters[index + 4], 0, 255));
            _style = foreground
                ? _style with { Foreground = color }
                : _style with { Background = color };
            return index + 4;
        }

        return index;
    }

    private void SetPrivateModes(IReadOnlyList<int> parameters, bool enabled)
    {
        foreach (var mode in parameters)
        {
            switch (mode)
            {
                case 1:
                    _applicationCursorKeys = enabled;
                    break;
                case 7:
                    _autoWrap = enabled;
                    if (!enabled)
                    {
                        _wrapPending = false;
                    }
                    break;
                case 25:
                    _cursorVisible = enabled;
                    break;
                case 47:
                case 1047:
                case 1049:
                    SetAlternateScreen(enabled);
                    break;
                case 2004:
                    _bracketedPasteMode = enabled;
                    break;
            }
        }
    }

    private void SetAlternateScreen(bool enabled)
    {
        if (enabled == _isAlternateScreen)
        {
            return;
        }

        if (enabled)
        {
            _normalScreen = new SavedScreen(_screen, _cursorRow, _cursorColumn, _style);
            _screen = CreateScreen(_columns, _rows);
            _cursorRow = 0;
            _cursorColumn = 0;
            _isAlternateScreen = true;
        }
        else if (_normalScreen is not null)
        {
            _screen = _normalScreen.Lines;
            _cursorRow = Math.Clamp(_normalScreen.CursorRow, 0, _rows - 1);
            _cursorColumn = Math.Clamp(_normalScreen.CursorColumn, 0, _columns - 1);
            _style = _normalScreen.Style;
            _normalScreen = null;
            _isAlternateScreen = false;
        }

        _scrollTop = 0;
        _scrollBottom = _rows - 1;
        _wrapPending = false;
    }

    private void SetScrollRegion(IReadOnlyList<int> parameters)
    {
        var top = Parameter(parameters, 0, 1) - 1;
        var bottom = Parameter(parameters, 1, _rows) - 1;

        if (top < 0 || bottom >= _rows || top >= bottom)
        {
            return;
        }

        _scrollTop = top;
        _scrollBottom = bottom;
        _cursorRow = 0;
        _cursorColumn = 0;
        _wrapPending = false;
    }

    private void MoveCursorRelative(int rowDelta, int columnDelta)
    {
        _cursorRow = Math.Clamp(_cursorRow + rowDelta, 0, _rows - 1);
        _cursorColumn = Math.Clamp(_cursorColumn + columnDelta, 0, _columns - 1);
        _wrapPending = false;
    }

    private void SaveCursor()
    {
        _savedCursorRow = _cursorRow;
        _savedCursorColumn = _cursorColumn;
    }

    private void RestoreCursor()
    {
        _cursorRow = Math.Clamp(_savedCursorRow, 0, _rows - 1);
        _cursorColumn = Math.Clamp(_savedCursorColumn, 0, _columns - 1);
        _wrapPending = false;
    }

    private void ResetTerminal()
    {
        _normalScreen = null;
        _isAlternateScreen = false;
        _screen = CreateScreen(_columns, _rows);
        _cursorRow = 0;
        _cursorColumn = 0;
        _savedCursorRow = 0;
        _savedCursorColumn = 0;
        _scrollTop = 0;
        _scrollBottom = _rows - 1;
        _style = TerminalStyle.Default;
        _autoWrap = true;
        _cursorVisible = true;
        _applicationCursorKeys = false;
        _bracketedPasteMode = false;
        _wrapPending = false;
    }

    private void ResizeScreen(
        List<TerminalLine> screen,
        int columns,
        int rows,
        ref int cursorRow,
        ref int cursorColumn,
        bool addRemovedToHistory)
    {
        foreach (var line in screen)
        {
            line.Resize(columns, TerminalStyle.Default);
            NormalizeWideCells(line, columns);
        }

        var rowsToRemove = Math.Max(0, screen.Count - rows);
        var rowsToRemoveFromTop = Math.Clamp(cursorRow - rows + 1, 0, rowsToRemove);

        for (var removedFromTop = 0; removedFromTop < rowsToRemoveFromTop; removedFromTop++)
        {
            var removed = screen[0];
            screen.RemoveAt(0);
            cursorRow--;
            if (addRemovedToHistory && !_isAlternateScreen)
            {
                AddToScrollback(removed);
            }
        }

        while (screen.Count > rows)
        {
            // When the cursor already fits in the smaller viewport, discard the
            // unused rows below it instead of scrolling current output away.
            screen.RemoveAt(screen.Count - 1);
        }

        while (screen.Count < rows)
        {
            screen.Add(new TerminalLine(columns, TerminalStyle.Default));
        }

        cursorRow = Math.Clamp(cursorRow, 0, rows - 1);
        cursorColumn = Math.Clamp(cursorColumn, 0, columns - 1);
    }

    private static void ClearWideCellAt(TerminalLine line, int column)
    {
        var cell = line.Cells[column];
        if (cell.IsContinuation && column > 0)
        {
            line.Cells[column - 1] = TerminalCell.Blank(cell.Style);
        }
        else if (cell.Width == 2 && column + 1 < line.Cells.Length)
        {
            line.Cells[column + 1] = TerminalCell.Blank(cell.Style);
        }
    }

    private void NormalizeWideCells(TerminalLine line) => NormalizeWideCells(line, _columns);

    private static void NormalizeWideCells(TerminalLine line, int columns)
    {
        for (var column = 0; column < columns; column++)
        {
            var cell = line.Cells[column];
            if (cell.IsContinuation)
            {
                if (column == 0 || line.Cells[column - 1].Width != 2)
                {
                    line.Cells[column] = TerminalCell.Blank(cell.Style);
                }
            }
            else if (cell.Width == 2)
            {
                if (column + 1 >= columns)
                {
                    line.Cells[column] = cell with { Width = 1 };
                }
                else
                {
                    line.Cells[column + 1] = new TerminalCell(string.Empty, cell.Style, 0, true);
                    column++;
                }
            }
        }
    }

    private static int GetCellWidth(Rune rune)
    {
        var category = Rune.GetUnicodeCategory(rune);
        if (category is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.EnclosingMark
            or UnicodeCategory.Format)
        {
            return 0;
        }

        var value = rune.Value;
        return value >= 0x1100 &&
               (value <= 0x115f ||
                value is 0x2329 or 0x232a ||
                (value >= 0x2e80 && value <= 0xa4cf && value != 0x303f) ||
                (value >= 0xac00 && value <= 0xd7a3) ||
                (value >= 0xf900 && value <= 0xfaff) ||
                (value >= 0xfe10 && value <= 0xfe19) ||
                (value >= 0xfe30 && value <= 0xfe6f) ||
                (value >= 0xff00 && value <= 0xff60) ||
                (value >= 0xffe0 && value <= 0xffe6) ||
                (value >= 0x1f300 && value <= 0x1faff) ||
                (value >= 0x20000 && value <= 0x3fffd))
            ? 2
            : 1;
    }

    private static void AppendLine(StringBuilder builder, TerminalLine line, bool trimTrailingSpaces)
    {
        var end = line.Cells.Length;
        if (trimTrailingSpaces)
        {
            while (end > 0 && IsBlank(line.Cells[end - 1]))
            {
                end--;
            }
        }

        for (var index = 0; index < end; index++)
        {
            var cell = line.Cells[index];
            if (!cell.IsContinuation)
            {
                builder.Append(cell.Text);
            }
        }

        if (!line.IsWrapped)
        {
            builder.AppendLine();
        }
    }

    private static bool IsBlank(TerminalCell cell) =>
        cell.IsContinuation || string.IsNullOrEmpty(cell.Text) || cell.Text == " ";

    private enum ParseState
    {
        Ground,
        Escape,
        EscapeCharacterSet,
        Csi,
        IgnoreCsi,
        Osc,
        OscEscape
    }

    private sealed class TerminalLine
    {
        public TerminalLine(int columns, TerminalStyle style)
        {
            Cells = new TerminalCell[columns];
            Array.Fill(Cells, TerminalCell.Blank(style));
        }

        public TerminalCell[] Cells { get; private set; }

        public bool IsWrapped { get; set; }

        public void Resize(int columns, TerminalStyle style)
        {
            if (columns == Cells.Length)
            {
                return;
            }

            var resized = new TerminalCell[columns];
            Array.Fill(resized, TerminalCell.Blank(style));
            Array.Copy(Cells, resized, Math.Min(Cells.Length, columns));
            Cells = resized;
        }

        public TerminalLineSnapshot Snapshot() =>
            new(Array.AsReadOnly((TerminalCell[])Cells.Clone()), IsWrapped);
    }

    private sealed class SavedScreen
    {
        public SavedScreen(List<TerminalLine> lines, int cursorRow, int cursorColumn, TerminalStyle style)
        {
            Lines = lines;
            CursorRow = cursorRow;
            CursorColumn = cursorColumn;
            Style = style;
        }

        public List<TerminalLine> Lines { get; }

        public int CursorRow { get; set; }

        public int CursorColumn { get; set; }

        public TerminalStyle Style { get; }
    }
}
