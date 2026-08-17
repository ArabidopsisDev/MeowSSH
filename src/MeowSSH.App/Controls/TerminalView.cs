using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;
using MeowSSH.Core.Terminal;

namespace MeowSSH.App.Controls;

/// <summary>
/// A lightweight native Avalonia terminal surface. Output decoding remains outside
/// the control: feed an assigned <see cref="TerminalBuffer"/> from the session output
/// stream and this view will observe its revision and repaint automatically.
/// </summary>
public sealed class TerminalView : Control
{
    private const double MinimumCellWidth = 1;
    private const double MinimumCellHeight = 1;
    private const int MaximumTerminalDimension = 4096;
    private const int MaximumPasteCharacters = 1_000_000;

    public static readonly DirectProperty<TerminalView, TerminalBuffer?> BufferProperty =
        AvaloniaProperty.RegisterDirect<TerminalView, TerminalBuffer?>(
            nameof(Buffer),
            control => control.Buffer,
            (control, value) => control.Buffer = value);

    public static readonly DirectProperty<TerminalView, ISshSession?> SessionProperty =
        AvaloniaProperty.RegisterDirect<TerminalView, ISshSession?>(
            nameof(Session),
            control => control.Session,
            (control, value) => control.Session = value);

    public static readonly DirectProperty<TerminalView, IReadOnlyList<TerminalSearchMatch>> SearchMatchesProperty =
        AvaloniaProperty.RegisterDirect<TerminalView, IReadOnlyList<TerminalSearchMatch>>(
            nameof(SearchMatches),
            control => control.SearchMatches,
            (control, value) => control.SearchMatches = value);

    public static readonly DirectProperty<TerminalView, TerminalSearchMatch?> ActiveSearchMatchProperty =
        AvaloniaProperty.RegisterDirect<TerminalView, TerminalSearchMatch?>(
            nameof(ActiveSearchMatch),
            control => control.ActiveSearchMatch,
            (control, value) => control.ActiveSearchMatch = value);

    public static readonly StyledProperty<FontFamily> TerminalFontFamilyProperty =
        AvaloniaProperty.Register<TerminalView, FontFamily>(
            nameof(TerminalFontFamily),
            new FontFamily("Cascadia Mono"));

    public static readonly StyledProperty<double> TerminalFontSizeProperty =
        AvaloniaProperty.Register<TerminalView, double>(
            nameof(TerminalFontSize),
            14d);

    public static readonly StyledProperty<Thickness> TerminalPaddingProperty =
        AvaloniaProperty.Register<TerminalView, Thickness>(
            nameof(TerminalPadding),
            new Thickness(10, 8));

    public static readonly StyledProperty<IBrush> TerminalBackgroundProperty =
        AvaloniaProperty.Register<TerminalView, IBrush>(
            nameof(TerminalBackground),
            new SolidColorBrush(Color.FromArgb(138, 7, 10, 18)));

    public static readonly StyledProperty<IBrush> TerminalForegroundProperty =
        AvaloniaProperty.Register<TerminalView, IBrush>(
            nameof(TerminalForeground),
            new SolidColorBrush(Color.FromRgb(232, 238, 255)));

    public static readonly StyledProperty<IBrush> SelectionBrushProperty =
        AvaloniaProperty.Register<TerminalView, IBrush>(
            nameof(SelectionBrush),
            new SolidColorBrush(Color.FromArgb(145, 104, 126, 255)));

    public static readonly StyledProperty<IBrush> CursorBrushProperty =
        AvaloniaProperty.Register<TerminalView, IBrush>(
            nameof(CursorBrush),
            new SolidColorBrush(Color.FromArgb(105, 244, 183, 219)));

    public static readonly StyledProperty<IBrush> SearchMatchBrushProperty =
        AvaloniaProperty.Register<TerminalView, IBrush>(
            nameof(SearchMatchBrush),
            new SolidColorBrush(Color.FromArgb(92, 213, 174, 57)));

    public static readonly StyledProperty<IBrush> ActiveSearchMatchBrushProperty =
        AvaloniaProperty.Register<TerminalView, IBrush>(
            nameof(ActiveSearchMatchBrush),
            new SolidColorBrush(Color.FromArgb(184, 236, 183, 67)));

    private static readonly Color[] XtermPalette = CreateXtermPalette();
    private static readonly IBrush[] XtermBrushes = XtermPalette
        .Select(color => (IBrush)new SolidColorBrush(color))
        .ToArray();
    private static readonly IBrush DefaultCellBackground =
        new SolidColorBrush(Color.FromRgb(7, 10, 18));

    private readonly DispatcherTimer _refreshTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(40)
    };
    private readonly DispatcherTimer _resizeTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(120)
    };

    private TerminalBuffer? _buffer;
    private ISshSession? _session;
    private IReadOnlyList<TerminalSearchMatch> _searchMatches = Array.Empty<TerminalSearchMatch>();
    private IReadOnlyDictionary<int, TerminalSearchMatch[]> _searchMatchesByLine =
        new Dictionary<int, TerminalSearchMatch[]>();
    private TerminalSearchMatch? _activeSearchMatch;
    private TerminalSnapshot? _snapshot;
    private ISshSession? _encodingSession;
    private Encoding? _inputEncoding;
    private Typeface _regularTypeface;
    private Typeface _boldTypeface;
    private Typeface _italicTypeface;
    private Typeface _boldItalicTypeface;
    private SelectionPoint? _selectionAnchor;
    private SelectionPoint? _selectionActive;
    private double _cellWidth = 8;
    private double _cellHeight = 18;
    private double _textOffsetY;
    private long _observedRevision = long.MinValue;
    private int _lastSentColumns = -1;
    private int _lastSentRows = -1;
    private int _lastSentPixelWidth = -1;
    private int _lastSentPixelHeight = -1;
    private bool _metricsDirty = true;
    private bool _isAttached;
    private bool _hasDraggedSelection;
    private int _scrollOffsetLines;
    private int _observedScrollbackLineCount;

    static TerminalView()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        AffectsRender<TerminalView>(
            TerminalFontFamilyProperty,
            TerminalFontSizeProperty,
            TerminalPaddingProperty,
            TerminalBackgroundProperty,
            TerminalForegroundProperty,
            SelectionBrushProperty,
            CursorBrushProperty,
            SearchMatchBrushProperty,
            ActiveSearchMatchBrushProperty);
    }

    public TerminalView()
    {
        Focusable = true;
        ClipToBounds = true;
        _refreshTimer.Tick += RefreshTimerOnTick;
        _resizeTimer.Tick += ResizeTimerOnTick;

        var copyItem = new MenuItem { Header = "复制选区" };
        copyItem.Click += (_, _) => _ = CopyToClipboardAsync();
        var pasteItem = new MenuItem { Header = "粘贴" };
        pasteItem.Click += (_, _) => _ = PasteFromClipboardAsync();
        var selectAllItem = new MenuItem { Header = "选择当前屏幕" };
        selectAllItem.Click += (_, _) => SelectAllVisible();
        var copyAllItem = new MenuItem { Header = "复制全部输出" };
        copyAllItem.Click += (_, _) => _ = CopyAllOutputAsync();
        var clearItem = new MenuItem { Header = "清屏  Ctrl+L" };
        clearItem.Click += (_, _) =>
        {
            ScrollViewport(-_scrollOffsetLines);
            _ = SendTextAsync("\x0c");
        };
        ContextMenu = new ContextMenu
        {
            ItemsSource = new object[]
            {
                copyItem,
                pasteItem,
                selectAllItem,
                copyAllItem,
                new Separator(),
                clearItem,
            },
        };
    }

    public event Action<Exception>? OperationFailed;

    public TerminalBuffer? Buffer
    {
        get => _buffer;
        set
        {
            if (SetAndRaise(BufferProperty, ref _buffer, value))
            {
                _observedRevision = long.MinValue;
                _selectionAnchor = null;
                _selectionActive = null;
                _hasDraggedSelection = false;
                _scrollOffsetLines = 0;
                _observedScrollbackLineCount = 0;
                PollBufferRevision();
                LocateActiveSearchMatch();
                ScheduleResize();
            }
        }
    }

    public ISshSession? Session
    {
        get => _session;
        set
        {
            if (ReferenceEquals(_session, value))
            {
                return;
            }

            if (_session is not null)
            {
                _session.StateChanged -= SessionOnStateChanged;
            }

            if (SetAndRaise(SessionProperty, ref _session, value))
            {
                _encodingSession = null;
                _inputEncoding = null;
                _lastSentColumns = -1;
                _lastSentRows = -1;
                _lastSentPixelWidth = -1;
                _lastSentPixelHeight = -1;

                if (value is not null && _isAttached)
                {
                    value.StateChanged += SessionOnStateChanged;
                }

                ScheduleResize();
            }
        }
    }

    public IReadOnlyList<TerminalSearchMatch> SearchMatches
    {
        get => _searchMatches;
        set
        {
            var normalized = value ?? Array.Empty<TerminalSearchMatch>();
            if (!SetAndRaise(SearchMatchesProperty, ref _searchMatches, normalized))
            {
                return;
            }

            _searchMatchesByLine = normalized
                .Where(match => match.AbsoluteLine >= 0
                    && match.StartColumn >= 0
                    && match.EndColumn > match.StartColumn)
                .GroupBy(match => match.AbsoluteLine)
                .ToDictionary(group => group.Key, group => group.ToArray());
            LocateActiveSearchMatch();
            InvalidateVisual();
        }
    }

    public TerminalSearchMatch? ActiveSearchMatch
    {
        get => _activeSearchMatch;
        set
        {
            if (SetAndRaise(ActiveSearchMatchProperty, ref _activeSearchMatch, value))
            {
                LocateActiveSearchMatch();
                InvalidateVisual();
            }
        }
    }

    public FontFamily TerminalFontFamily
    {
        get => GetValue(TerminalFontFamilyProperty);
        set => SetValue(TerminalFontFamilyProperty, value);
    }

    public double TerminalFontSize
    {
        get => GetValue(TerminalFontSizeProperty);
        set => SetValue(TerminalFontSizeProperty, value);
    }

    public Thickness TerminalPadding
    {
        get => GetValue(TerminalPaddingProperty);
        set => SetValue(TerminalPaddingProperty, value);
    }

    public IBrush TerminalBackground
    {
        get => GetValue(TerminalBackgroundProperty);
        set => SetValue(TerminalBackgroundProperty, value);
    }

    public IBrush TerminalForeground
    {
        get => GetValue(TerminalForegroundProperty);
        set => SetValue(TerminalForegroundProperty, value);
    }

    public IBrush SelectionBrush
    {
        get => GetValue(SelectionBrushProperty);
        set => SetValue(SelectionBrushProperty, value);
    }

    public IBrush CursorBrush
    {
        get => GetValue(CursorBrushProperty);
        set => SetValue(CursorBrushProperty, value);
    }

    public IBrush SearchMatchBrush
    {
        get => GetValue(SearchMatchBrushProperty);
        set => SetValue(SearchMatchBrushProperty, value);
    }

    public IBrush ActiveSearchMatchBrush
    {
        get => GetValue(ActiveSearchMatchBrushProperty);
        set => SetValue(ActiveSearchMatchBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        EnsureCellMetrics();

        var bounds = new Rect(Bounds.Size);
        context.DrawRectangle(TerminalBackground, null, bounds);

        var snapshot = _snapshot;
        if (snapshot is null || snapshot.Lines.Count == 0)
        {
            return;
        }

        var padding = TerminalPadding;
        var availableWidth = Math.Max(0, Bounds.Width - padding.Left - padding.Right);
        var availableHeight = Math.Max(0, Bounds.Height - padding.Top - padding.Bottom);
        var visibleColumns = Math.Min(snapshot.Columns, Math.Max(0, (int)Math.Floor(availableWidth / _cellWidth)));
        var visibleRows = Math.Min(snapshot.Rows, Math.Max(0, (int)Math.Floor(availableHeight / _cellHeight)));
        var viewportStartLine = snapshot.ScrollbackLineCount - _scrollOffsetLines;

        for (var row = 0; row < visibleRows && row < snapshot.Lines.Count; row++)
        {
            var line = snapshot.Lines[row];
            var absoluteLine = viewportStartLine + row;
            for (var column = 0; column < visibleColumns && column < line.Cells.Count; column++)
            {
                var cell = line.Cells[column];
                var cellColumns = Math.Max(1, cell.Width);
                var cellRect = new Rect(
                    padding.Left + (column * _cellWidth),
                    padding.Top + (row * _cellHeight),
                    Math.Min(cellColumns, visibleColumns - column) * _cellWidth,
                    _cellHeight);
                var selected = IsCellSelected(row, column);
                var searchBackground = ResolveSearchHighlight(absoluteLine, column);
                var background = selected
                    ? SelectionBrush
                    : searchBackground ?? ResolveBackground(cell.Style);

                if (background is not null)
                {
                    context.DrawRectangle(background, null, cellRect);
                }

                if (snapshot.CursorVisible
                    && IsFocused
                    && row == snapshot.CursorRow
                    && column == snapshot.CursorColumn)
                {
                    context.DrawRectangle(CursorBrush, null, cellRect);
                }

                if (cell.IsContinuation
                    || string.IsNullOrEmpty(cell.Text)
                    || cell.Text == " "
                    || cell.Style.Hidden)
                {
                    continue;
                }

                var foreground = ResolveForeground(cell.Style);
                var text = new FormattedText(
                    cell.Text,
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    SelectTypeface(cell.Style),
                    Math.Max(1, TerminalFontSize),
                    foreground);
                var origin = new Point(cellRect.X, cellRect.Y + _textOffsetY);
                context.DrawText(text, origin);

                if (cell.Style.Underline)
                {
                    var y = cellRect.Bottom - 2;
                    context.DrawLine(new Pen(foreground, 1), new Point(cellRect.X, y), new Point(cellRect.Right, y));
                }

                if (cell.Style.Strikethrough)
                {
                    var y = cellRect.Y + (_cellHeight * 0.55);
                    context.DrawLine(new Pen(foreground, 1), new Point(cellRect.X, y), new Point(cellRect.Right, y));
                }
            }
        }

        DrawScrollbackIndicator(context, bounds);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        if (Session is not null)
        {
            Session.StateChanged -= SessionOnStateChanged;
            Session.StateChanged += SessionOnStateChanged;
        }

        PollBufferRevision();
        _refreshTimer.Start();
        ScheduleResize();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _isAttached = false;
        if (Session is not null)
        {
            Session.StateChanged -= SessionOnStateChanged;
        }

        _refreshTimer.Stop();
        _resizeTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        ScheduleResize();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == TerminalFontFamilyProperty
            || change.Property == TerminalFontSizeProperty
            || change.Property == TerminalPaddingProperty)
        {
            _metricsDirty = true;
            ScheduleResize();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        var modifiers = e.KeyModifiers;
        var control = (modifiers & KeyModifiers.Control) != 0;
        var shift = (modifiers & KeyModifiers.Shift) != 0;
        var meta = (modifiers & KeyModifiers.Meta) != 0;
        var alt = (modifiers & KeyModifiers.Alt) != 0;

        if (shift && !control && !meta && !alt && e.Key is Key.PageUp or Key.PageDown)
        {
            var pageSize = Math.Max(1, (_snapshot?.Rows ?? 1) - 2);
            ScrollViewport(e.Key == Key.PageUp ? pageSize : -pageSize);
            e.Handled = true;
            return;
        }

        if (_scrollOffsetLines > 0 && modifiers == KeyModifiers.None && e.Key == Key.End)
        {
            ScrollViewport(-_scrollOffsetLines);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.C && ((control && shift) || meta))
        {
            e.Handled = true;
            _ = CopyToClipboardAsync();
            return;
        }

        if (e.Key == Key.V && ((control && shift) || meta))
        {
            e.Handled = true;
            _ = PasteFromClipboardAsync();
            return;
        }

        string? sequence = null;
        if (control && !alt && e.Key is >= Key.A and <= Key.Z)
        {
            sequence = new string((char)((e.Key - Key.A) + 1), 1);
        }
        else if (control && !alt && e.Key == Key.Space)
        {
            sequence = "\0";
        }
        else
        {
            sequence = GetSpecialKeySequence(e.Key, shift);
        }

        if (sequence is null)
        {
            return;
        }

        if (alt)
        {
            sequence = "\x1b" + sequence;
        }

        e.Handled = true;
        ScrollViewport(-_scrollOffsetLines);
        _ = SendTextAsync(sequence);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);

        if (!string.IsNullOrEmpty(e.Text))
        {
            e.Handled = true;
            ScrollViewport(-_scrollOffsetLines);
            _ = SendTextAsync(e.Text);
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        if (e.Delta.Y == 0 || _snapshot?.IsAlternateScreen == true)
        {
            return;
        }

        var lines = Math.Max(1, (int)Math.Round(Math.Abs(e.Delta.Y) * 3));
        ScrollViewport(e.Delta.Y > 0 ? lines : -lines);
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();

        var point = e.GetCurrentPoint(this);
        if (point.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
        {
            return;
        }

        var cell = PointToCell(point.Position);
        if (cell is null)
        {
            return;
        }

        _selectionAnchor = cell;
        _selectionActive = cell;
        _hasDraggedSelection = false;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (_selectionAnchor is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var cell = PointToCell(e.GetPosition(this));
        if (cell is null)
        {
            return;
        }

        if (_selectionActive != cell)
        {
            _selectionActive = cell;
            _hasDraggedSelection = _selectionAnchor != _selectionActive;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (e.InitialPressMouseButton == MouseButton.Left && _selectionAnchor is not null)
        {
            var cell = PointToCell(e.GetPosition(this));
            if (cell is not null)
            {
                _selectionActive = cell;
                _hasDraggedSelection = _selectionAnchor != _selectionActive;
            }

            e.Pointer.Capture(null);
            e.Handled = true;
            InvalidateVisual();
        }
    }

    private void RefreshTimerOnTick(object? sender, EventArgs e) => PollBufferRevision();

    private async void ResizeTimerOnTick(object? sender, EventArgs e)
    {
        _resizeTimer.Stop();

        try
        {
            await ApplyTerminalSizeAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
    }

    private void PollBufferRevision()
    {
        var buffer = Buffer;
        if (buffer is null)
        {
            if (_snapshot is not null)
            {
                _snapshot = null;
                _observedRevision = long.MinValue;
                InvalidateVisual();
            }

            return;
        }

        var revision = buffer.Revision;
        if (_snapshot is not null && revision == _observedRevision)
        {
            return;
        }

        var historyCount = buffer.ScrollbackLineCount;
        if (_scrollOffsetLines > 0 && historyCount > _observedScrollbackLineCount)
        {
            _scrollOffsetLines = Math.Min(
                historyCount,
                _scrollOffsetLines + (historyCount - _observedScrollbackLineCount));
        }

        _scrollOffsetLines = Math.Clamp(_scrollOffsetLines, 0, historyCount);
        var snapshot = buffer.SnapshotViewport(_scrollOffsetLines);
        if (snapshot.IsAlternateScreen && _scrollOffsetLines != 0)
        {
            _scrollOffsetLines = 0;
            snapshot = buffer.SnapshotViewport();
        }

        if (_snapshot is null || snapshot.Revision != _observedRevision)
        {
            if (_snapshot is not null
                && (_snapshot.Columns != snapshot.Columns || _snapshot.Rows != snapshot.Rows))
            {
                _selectionAnchor = null;
                _selectionActive = null;
                _hasDraggedSelection = false;
            }

            _snapshot = snapshot;
            _observedRevision = snapshot.Revision;
            _observedScrollbackLineCount = snapshot.ScrollbackLineCount;
            InvalidateVisual();
        }
    }

    private void ScrollViewport(int deltaLines)
    {
        if (deltaLines == 0 || Buffer is not { } buffer)
        {
            return;
        }

        var maximum = _snapshot?.IsAlternateScreen == true ? 0 : buffer.ScrollbackLineCount;
        var next = Math.Clamp(_scrollOffsetLines + deltaLines, 0, maximum);
        if (next == _scrollOffsetLines)
        {
            return;
        }

        _scrollOffsetLines = next;
        _selectionAnchor = null;
        _selectionActive = null;
        _hasDraggedSelection = false;
        _observedRevision = long.MinValue;
        PollBufferRevision();
    }

    private void LocateActiveSearchMatch()
    {
        if (ActiveSearchMatch is not { } match || Buffer is not { } buffer)
        {
            return;
        }

        var historyCount = buffer.ScrollbackLineCount;
        var screenRows = Math.Max(1, buffer.Rows);
        if (match.AbsoluteLine < 0 || match.AbsoluteLine >= historyCount + screenRows)
        {
            return;
        }

        if (_snapshot?.IsAlternateScreen == true)
        {
            if (_scrollOffsetLines != 0)
            {
                _scrollOffsetLines = 0;
                _observedRevision = long.MinValue;
                PollBufferRevision();
            }

            return;
        }

        var viewportStart = historyCount - _scrollOffsetLines;
        if (match.AbsoluteLine >= viewportStart
            && match.AbsoluteLine < viewportStart + screenRows)
        {
            return;
        }

        var desiredStart = Math.Clamp(
            match.AbsoluteLine - (screenRows / 2),
            0,
            historyCount);
        var desiredOffset = historyCount - desiredStart;
        if (desiredOffset == _scrollOffsetLines)
        {
            return;
        }

        _scrollOffsetLines = desiredOffset;
        _selectionAnchor = null;
        _selectionActive = null;
        _hasDraggedSelection = false;
        _observedRevision = long.MinValue;
        PollBufferRevision();
    }

    private void DrawScrollbackIndicator(DrawingContext context, Rect bounds)
    {
        if (_scrollOffsetLines <= 0)
        {
            return;
        }

        var text = new FormattedText(
            $"历史 −{_scrollOffsetLines} 行 · End 返回",
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            _regularTypeface,
            Math.Max(10, TerminalFontSize - 2),
            TerminalForeground);
        const double horizontalPadding = 7;
        const double verticalPadding = 3;
        var width = text.Width + (horizontalPadding * 2);
        var height = text.Height + (verticalPadding * 2);
        var x = Math.Max(0, bounds.Right - width - TerminalPadding.Right);
        var y = TerminalPadding.Top;
        var background = new SolidColorBrush(Color.FromArgb(224, 11, 13, 17));
        context.DrawRectangle(background, null, new Rect(x, y, width, height));
        context.DrawText(text, new Point(x + horizontalPadding, y + verticalPadding));
    }

    private void ScheduleResize()
    {
        if (!_isAttached)
        {
            return;
        }

        _resizeTimer.Stop();
        _resizeTimer.Start();
    }

    private async Task ApplyTerminalSizeAsync()
    {
        EnsureCellMetrics();

        var padding = TerminalPadding;
        var contentWidth = Math.Max(0, Bounds.Width - padding.Left - padding.Right);
        var contentHeight = Math.Max(0, Bounds.Height - padding.Top - padding.Bottom);
        if (contentWidth < MinimumCellWidth || contentHeight < MinimumCellHeight)
        {
            // Avalonia can attach a control before its first layout pass. Treating
            // that transient zero-sized surface as a real 1 x 1 terminal would
            // push the current screen into scrollback and leave a blank viewport.
            return;
        }

        var columns = Math.Clamp((int)Math.Floor(contentWidth / _cellWidth), 1, MaximumTerminalDimension);
        var rows = Math.Clamp((int)Math.Floor(contentHeight / _cellHeight), 1, MaximumTerminalDimension);
        var buffer = Buffer;

        if (buffer is not null && (buffer.Columns != columns || buffer.Rows != rows))
        {
            buffer.Resize(columns, rows);
            PollBufferRevision();
        }

        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1d;
        var pixelWidth = Math.Max(0, (int)Math.Round(contentWidth * scaling));
        var pixelHeight = Math.Max(0, (int)Math.Round(contentHeight * scaling));
        var session = Session;
        if (session is null
            || session.State != SessionConnectionState.Connected
            || (_lastSentColumns == columns
                && _lastSentRows == rows
                && _lastSentPixelWidth == pixelWidth
                && _lastSentPixelHeight == pixelHeight))
        {
            return;
        }

        await session.ResizeAsync(
            new TerminalSize(columns, rows, pixelWidth, pixelHeight),
            CancellationToken.None);
        _lastSentColumns = columns;
        _lastSentRows = rows;
        _lastSentPixelWidth = pixelWidth;
        _lastSentPixelHeight = pixelHeight;
    }

    private void SessionOnStateChanged(object? sender, SessionStateChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, Session) || e.CurrentState != SessionConnectionState.Connected)
        {
            return;
        }

        Dispatcher.UIThread.Post(ScheduleResize, DispatcherPriority.Background);
    }

    private string? GetSpecialKeySequence(Key key, bool shift)
    {
        var applicationCursor = _snapshot?.ApplicationCursorKeys == true;

        return key switch
        {
            Key.Enter => "\r",
            Key.Back => "\x7f",
            Key.Tab when shift => "\x1b[Z",
            Key.Tab => "\t",
            Key.Escape => "\x1b",
            Key.Up => applicationCursor ? "\x1bOA" : "\x1b[A",
            Key.Down => applicationCursor ? "\x1bOB" : "\x1b[B",
            Key.Right => applicationCursor ? "\x1bOC" : "\x1b[C",
            Key.Left => applicationCursor ? "\x1bOD" : "\x1b[D",
            Key.Home => applicationCursor ? "\x1bOH" : "\x1b[H",
            Key.End => applicationCursor ? "\x1bOF" : "\x1b[F",
            Key.Insert => "\x1b[2~",
            Key.Delete => "\x1b[3~",
            Key.PageUp => "\x1b[5~",
            Key.PageDown => "\x1b[6~",
            Key.F1 => "\x1bOP",
            Key.F2 => "\x1bOQ",
            Key.F3 => "\x1bOR",
            Key.F4 => "\x1bOS",
            Key.F5 => "\x1b[15~",
            Key.F6 => "\x1b[17~",
            Key.F7 => "\x1b[18~",
            Key.F8 => "\x1b[19~",
            Key.F9 => "\x1b[20~",
            Key.F10 => "\x1b[21~",
            Key.F11 => "\x1b[23~",
            Key.F12 => "\x1b[24~",
            _ => null
        };
    }

    private async Task SendTextAsync(string text)
    {
        var session = Session;
        if (session is null || session.State != SessionConnectionState.Connected || string.IsNullOrEmpty(text))
        {
            return;
        }

        try
        {
            var bytes = GetInputEncoding(session).GetBytes(text);
            await session.SendAsync(bytes, CancellationToken.None);
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
    }

    private async Task CopyToClipboardAsync()
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
            {
                return;
            }

            var text = _hasDraggedSelection ? GetSelectedText(_snapshot) : null;
            if (!string.IsNullOrEmpty(text))
            {
                await clipboard.SetTextAsync(text);
                await clipboard.FlushAsync();
            }
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
    }

    private async Task CopyAllOutputAsync()
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            var text = Buffer?.GetText(includeScrollback: true, trimTrailingSpaces: true);
            if (clipboard is not null && !string.IsNullOrEmpty(text))
            {
                await clipboard.SetTextAsync(text);
                await clipboard.FlushAsync();
            }
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
    }

    private void SelectAllVisible()
    {
        var snapshot = _snapshot;
        if (snapshot is null || snapshot.Lines.Count == 0 || snapshot.Columns <= 0)
        {
            return;
        }

        _selectionAnchor = new SelectionPoint(0, 0);
        _selectionActive = new SelectionPoint(snapshot.Lines.Count - 1, snapshot.Columns - 1);
        _hasDraggedSelection = true;
        InvalidateVisual();
    }

    private async Task PasteFromClipboardAsync()
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            var text = clipboard is null ? null : await clipboard.TryGetTextAsync();
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            if (text.Length > MaximumPasteCharacters)
            {
                text = text[..MaximumPasteCharacters];
            }

            text = text.Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .Replace("\0", string.Empty, StringComparison.Ordinal);

            if (_snapshot?.BracketedPasteMode == true)
            {
                text = "\x1b[200~" + text + "\x1b[201~";
            }

            await SendTextAsync(text);
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
    }

    private Encoding GetInputEncoding(ISshSession session)
    {
        if (ReferenceEquals(_encodingSession, session) && _inputEncoding is not null)
        {
            return _inputEncoding;
        }

        try
        {
            _inputEncoding = Encoding.GetEncoding(
                string.IsNullOrWhiteSpace(session.Profile.EncodingName)
                    ? "utf-8"
                    : session.Profile.EncodingName,
                EncoderFallback.ReplacementFallback,
                DecoderFallback.ReplacementFallback);
        }
        catch (ArgumentException)
        {
            _inputEncoding = Encoding.UTF8;
        }

        _encodingSession = session;
        return _inputEncoding;
    }

    private void EnsureCellMetrics()
    {
        if (!_metricsDirty)
        {
            return;
        }

        var family = TerminalFontFamily ?? FontFamily.Default;
        var size = double.IsFinite(TerminalFontSize) && TerminalFontSize > 0
            ? TerminalFontSize
            : 14d;
        _regularTypeface = new Typeface(family, FontStyle.Normal, FontWeight.Normal);
        _boldTypeface = new Typeface(family, FontStyle.Normal, FontWeight.Bold);
        _italicTypeface = new Typeface(family, FontStyle.Italic, FontWeight.Normal);
        _boldItalicTypeface = new Typeface(family, FontStyle.Italic, FontWeight.Bold);

        var probe = new FormattedText(
            "M",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            _regularTypeface,
            size,
            TerminalForeground);
        _cellWidth = Math.Max(MinimumCellWidth, probe.WidthIncludingTrailingWhitespace);
        _cellHeight = Math.Max(MinimumCellHeight, Math.Ceiling(probe.Height * 1.18));
        _textOffsetY = Math.Max(0, (_cellHeight - probe.Height) / 2);
        _metricsDirty = false;
    }

    private Typeface SelectTypeface(TerminalStyle style) =>
        (style.Bold, style.Italic) switch
        {
            (true, true) => _boldItalicTypeface,
            (true, false) => _boldTypeface,
            (false, true) => _italicTypeface,
            _ => _regularTypeface
        };

    private IBrush ResolveForeground(TerminalStyle style)
    {
        var color = style.Inverse ? style.Background : style.Foreground;
        if (color.Kind == TerminalColorKind.Default)
        {
            return style.Inverse ? DefaultCellBackground : TerminalForeground;
        }

        return ResolveBrush(color);
    }

    private IBrush? ResolveBackground(TerminalStyle style)
    {
        var color = style.Inverse ? style.Foreground : style.Background;
        if (color.Kind == TerminalColorKind.Default)
        {
            return style.Inverse ? TerminalForeground : null;
        }

        return ResolveBrush(color);
    }

    private IBrush? ResolveSearchHighlight(int absoluteLine, int column)
    {
        if (ActiveSearchMatch is { } active
            && active.AbsoluteLine == absoluteLine
            && column >= active.StartColumn
            && column < active.EndColumn)
        {
            return ActiveSearchMatchBrush;
        }

        if (!_searchMatchesByLine.TryGetValue(absoluteLine, out var matches))
        {
            return null;
        }

        foreach (var match in matches)
        {
            if (column >= match.StartColumn && column < match.EndColumn)
            {
                return SearchMatchBrush;
            }
        }

        return null;
    }

    private static IBrush ResolveBrush(TerminalColor color) => color.Kind switch
    {
        TerminalColorKind.Indexed => XtermBrushes[color.Index],
        TerminalColorKind.Rgb => new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue)),
        _ => XtermBrushes[7]
    };

    private SelectionPoint? PointToCell(Point point)
    {
        EnsureCellMetrics();
        var snapshot = _snapshot;
        if (snapshot is null)
        {
            return null;
        }

        var padding = TerminalPadding;
        var column = (int)Math.Floor((point.X - padding.Left) / _cellWidth);
        var row = (int)Math.Floor((point.Y - padding.Top) / _cellHeight);
        column = Math.Clamp(column, 0, snapshot.Columns - 1);
        row = Math.Clamp(row, 0, snapshot.Rows - 1);
        return new SelectionPoint(row, column);
    }

    private bool IsCellSelected(int row, int column)
    {
        if (!_hasDraggedSelection || _selectionAnchor is null || _selectionActive is null)
        {
            return false;
        }

        var (start, end) = NormalizeSelection(_selectionAnchor.Value, _selectionActive.Value);
        var point = new SelectionPoint(row, column);
        return point.CompareTo(start) >= 0 && point.CompareTo(end) <= 0;
    }

    private string? GetSelectedText(TerminalSnapshot? snapshot)
    {
        if (snapshot is null || _selectionAnchor is null || _selectionActive is null)
        {
            return null;
        }

        var (start, end) = NormalizeSelection(_selectionAnchor.Value, _selectionActive.Value);
        var builder = new StringBuilder();

        for (var row = start.Row; row <= end.Row && row < snapshot.Lines.Count; row++)
        {
            var line = snapshot.Lines[row];
            var firstColumn = row == start.Row ? start.Column : 0;
            var lastColumn = row == end.Row ? end.Column : snapshot.Columns - 1;
            lastColumn = Math.Min(lastColumn, line.Cells.Count - 1);

            for (var column = firstColumn; column <= lastColumn; column++)
            {
                var cell = line.Cells[column];
                if (!cell.IsContinuation)
                {
                    builder.Append(cell.Text);
                }
            }

            if (row < end.Row && !line.IsWrapped)
            {
                builder.AppendLine();
            }
        }

        return builder.ToString().TrimEnd(' ');
    }

    private static (SelectionPoint Start, SelectionPoint End) NormalizeSelection(
        SelectionPoint first,
        SelectionPoint second) =>
        first.CompareTo(second) <= 0 ? (first, second) : (second, first);

    private void ReportFailure(Exception exception)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            OperationFailed?.Invoke(exception);
        }
        else
        {
            Dispatcher.UIThread.Post(() => OperationFailed?.Invoke(exception));
        }
    }

    private static Color[] CreateXtermPalette()
    {
        var palette = new Color[256];
        var system = new[]
        {
            0x000000u, 0xcd3131u, 0x0dbc79u, 0xe5e510u,
            0x2472c8u, 0xbc3fbcU, 0x11a8cdu, 0xe5e5e5u,
            0x666666u, 0xf14c4cu, 0x23d18bu, 0xf5f543u,
            0x3b8eeau, 0xd670d6u, 0x29b8dbu, 0xffffffu
        };

        for (var index = 0; index < system.Length; index++)
        {
            palette[index] = FromRgb24(system[index]);
        }

        var levels = new byte[] { 0, 95, 135, 175, 215, 255 };
        var paletteIndex = 16;
        for (var red = 0; red < 6; red++)
        {
            for (var green = 0; green < 6; green++)
            {
                for (var blue = 0; blue < 6; blue++)
                {
                    palette[paletteIndex++] = Color.FromRgb(levels[red], levels[green], levels[blue]);
                }
            }
        }

        for (var index = 232; index < 256; index++)
        {
            var level = (byte)(8 + ((index - 232) * 10));
            palette[index] = Color.FromRgb(level, level, level);
        }

        return palette;
    }

    private static Color FromRgb24(uint value) => Color.FromRgb(
        (byte)(value >> 16),
        (byte)(value >> 8),
        (byte)value);

    private readonly record struct SelectionPoint(int Row, int Column) : IComparable<SelectionPoint>
    {
        public int CompareTo(SelectionPoint other)
        {
            var rowComparison = Row.CompareTo(other.Row);
            return rowComparison != 0 ? rowComparison : Column.CompareTo(other.Column);
        }
    }
}
