using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Search;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Core.Settings;
using ScriptWorkbench.Core.Validation;

namespace ScriptWorkbench.Editor;

/// <summary>Skript-Editor auf Basis von AvalonEdit mit Inno/Pascal-Hervorhebung, Faltung, Vervollständigung,
/// Lesezeichen, Haltepunkten und Syntaxprüfung.</summary>
public sealed partial class ScriptEditor : TextEditor
{
    public LineStateCache Cache { get; }
    private readonly InnoColorizer _colorizer;
    private FoldingManager? _folding;
    private readonly ScriptFoldingStrategy _foldingStrategy = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private CompletionWindow? _completion;
    private int _changeLine, _changeLineCount;
    private ToolTip? _toolTip;

    public HashSet<int> Breakpoints { get; } = new();
    public SortedDictionary<int, int> Bookmarks { get; } = new();
    public int DebugLine { get; private set; } = -1;
    public int ErrorLine { get; private set; } = -1;
    public List<Diagnostic> Diagnostics { get; private set; } = new();
    public bool ShowDiagnostics { get; set; } = true;
    /// <summary>Liefert true, wenn der Compiler für die Zeile (0-basiert) Code erzeugt hat (nur beim Debuggen gesetzt).</summary>
    public Func<int, bool>? HasCodeAt { get; set; }
    public bool AutoComplete { get; set; } = true;

    public event Action? BreakpointsChanged;
    public event Action<string>? IncludeRequested;
    public event Action? CaretMoved;
    public event Action? DiagnosticsUpdated;

    public ScriptEditor()
    {
        Cache = new LineStateCache(Document);
        _colorizer = new InnoColorizer(Cache);
        TextArea.TextView.LineTransformers.Add(_colorizer);
        TextArea.LeftMargins.Insert(0, new MarkerMargin(this));
        TextArea.TextView.BackgroundRenderers.Add(new LineHighlighter(this));
        Options.AllowToggleOverstrikeMode = true;
        Options.EnableHyperlinks = false;
        Options.EnableEmailHyperlinks = false;
        Options.ShowBoxForControlCharacters = true;
        SearchPanel.Install(TextArea).MarkerBrush = new SolidColorBrush(Color.FromArgb(0x70, 0xD9, 0x9A, 0x1E));
        DocumentChanged += (_, _) => Rebind();
        Rebind();
        _timer.Tick += (_, _) => { _timer.Stop(); RefreshAnalysis(); };
        TextArea.TextEntered += OnTextEntered;
        TextArea.TextEntering += OnTextEntering;
        TextArea.Caret.PositionChanged += (_, _) => CaretMoved?.Invoke();
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseLeftButtonDown += OnPreviewMouseDown;
        MouseHover += OnMouseHover;
        MouseHoverStopped += (_, _) => { if (_toolTip != null) _toolTip.IsOpen = false; };
        Loaded += (_, _) => RefreshAnalysis();
    }

    private TextDocument? _boundDoc;
    private void Rebind()
    {
        if (_boundDoc != null) { _boundDoc.Changing -= OnChanging; _boundDoc.Changed -= OnChanged; }
        _boundDoc = Document;
        if (_boundDoc == null) return;
        _boundDoc.Changing += OnChanging;
        _boundDoc.Changed += OnChanged;
        if (_folding != null) FoldingManager.Uninstall(_folding);
        _folding = FoldingManager.Install(TextArea);
    }

    public void ApplySettings(AppSettings s)
    {
        FontFamily = new FontFamily(s.FontFamily);
        FontSize = s.FontSize;
        Options.IndentationSize = s.TabWidth;
        Options.ConvertTabsToSpaces = s.TabsToSpaces;
        Options.EnableVirtualSpace = s.CursorBeyondEol;
        Options.HighlightCurrentLine = s.HighlightCurrentLine;
        Options.ShowColumnRuler = s.ShowRightMargin;
        Options.ColumnRulerPosition = s.RightMargin;
        WordWrap = s.WordWrap;
        ShowLineNumbers = s.ShowLineNumbers;
        TextArea.IndentationStrategy = s.AutoIndent ? new ICSharpCode.AvalonEdit.Indentation.DefaultIndentationStrategy() : null;
        AutoComplete = s.AutoComplete;
        ShowDiagnostics = s.UnderlineErrors;
        _colorizer.Enabled = s.SyntaxHighlighting;
        _colorizer.ApplySettings(s);
        Background = BrushOf(s.EditorBackground);
        Foreground = BrushOf(s.EditorForeground);
        TextArea.Caret.CaretBrush = BrushOf(s.CaretColor);
        TextArea.TextView.CurrentLineBackground = BrushOf(s.CurrentLineColor);
        TextArea.TextView.CurrentLineBorder = new Pen(BrushOf(s.CurrentLineColor), 1);
        LineNumbersForeground = new SolidColorBrush(Color.FromRgb(0x8A, 0x97, 0xA3));
        TextArea.TextView.Redraw();
    }

    private static SolidColorBrush BrushOf(string hex)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); } catch { return Brushes.Black; }
    }

    // --- Zeilen verschieben Haltepunkte/Lesezeichen mit
    private void OnChanging(object? sender, DocumentChangeEventArgs e)
    {
        _changeLine = Document.GetLineByOffset(e.Offset).LineNumber - 1;
        _changeLineCount = Document.LineCount;
    }

    private void OnChanged(object? sender, DocumentChangeEventArgs e)
    {
        int delta = Document.LineCount - _changeLineCount;
        if (delta != 0)
        {
            var moved = Breakpoints.Select(b => b > _changeLine ? Math.Max(_changeLine, b + delta) : b).ToHashSet();
            Breakpoints.Clear(); foreach (var b in moved) Breakpoints.Add(b);
            foreach (var k in Bookmarks.Keys.ToList()) if (Bookmarks[k] > _changeLine) Bookmarks[k] = Math.Max(_changeLine, Bookmarks[k] + delta);
        }
        ErrorLine = -1;
        _timer.Stop(); _timer.Start();
    }

    public void RefreshAnalysis()
    {
        if (_folding != null) _foldingStrategy.Update(_folding, Document, Cache);
        if (ShowDiagnostics)
        {
            try { Diagnostics = ScriptValidator.Validate(ScriptModel.Parse(Document.Text)); } catch { Diagnostics = new(); }
        }
        else Diagnostics = new();
        TextArea.TextView.InvalidateLayer(ICSharpCode.AvalonEdit.Rendering.KnownLayer.Background);
        DiagnosticsUpdated?.Invoke();
    }

    // --- Debug/Fehler-Markierung
    public void SetDebugLine(int line)
    {
        DebugLine = line;
        if (line >= 0) GotoLine(line + 1, select: false);
        Redraw();
    }

    public void SetErrorLine(int line)
    {
        ErrorLine = line;
        if (line >= 0) GotoLine(line + 1, select: false);
        Redraw();
    }

    private void Redraw()
    {
        TextArea.TextView.InvalidateLayer(ICSharpCode.AvalonEdit.Rendering.KnownLayer.Background);
        foreach (var m in TextArea.LeftMargins) m.InvalidateVisual();
    }

    public void ToggleBreakpoint(int line)
    {
        if (!Breakpoints.Remove(line)) Breakpoints.Add(line);
        Redraw();
        BreakpointsChanged?.Invoke();
    }

    public void ToggleBookmark(int digit)
    {
        int line = TextArea.Caret.Line - 1;
        if (Bookmarks.TryGetValue(digit, out var l) && l == line) Bookmarks.Remove(digit);
        else Bookmarks[digit] = line;
        Redraw();
    }

    public void GotoBookmark(int digit)
    {
        if (Bookmarks.TryGetValue(digit, out var l)) GotoLine(l + 1, select: false);
    }

    public void GotoLine(int line1, bool select = true)
    {
        line1 = Math.Clamp(line1, 1, Document.LineCount);
        var dl = Document.GetLineByNumber(line1);
        TextArea.Caret.Offset = dl.Offset;
        if (select) Select(dl.Offset, dl.Length); else SelectionLength = 0;
        ScrollTo(line1, 1);
        TextArea.Focus();
    }

    public void SelectRange(int offset, int length)
    {
        offset = Math.Clamp(offset, 0, Document.TextLength);
        length = Math.Clamp(length, 0, Document.TextLength - offset);
        Select(offset, length);
        var loc = Document.GetLocation(offset);
        ScrollTo(loc.Line, loc.Column);
        TextArea.Focus();
    }

    /// <summary>Kommentar umschalten: ";" im Inno-Teil, "//" in [Code].</summary>
    public void ToggleComment()
    {
        int startLine = Document.GetLineByOffset(SelectionStart).LineNumber;
        int endLine = Document.GetLineByOffset(SelectionStart + SelectionLength).LineNumber;
        if (SelectionLength > 0 && Document.GetLineByNumber(endLine).Offset == SelectionStart + SelectionLength && endLine > startLine) endLine--;
        var lines = Enumerable.Range(startLine, endLine - startLine + 1).Select(Document.GetLineByNumber).ToList();
        string Prefix(DocumentLine l) => LineStateCache.IsCode(Cache.SectionOf(l.LineNumber)) ? "//" : ";";
        bool allCommented = lines.Where(l => Document.GetText(l).Trim().Length > 0)
            .All(l => Document.GetText(l).TrimStart().StartsWith(Prefix(l)));
        using (Document.RunUpdate())
        {
            foreach (var l in Enumerable.Reverse(lines))
            {
                var text = Document.GetText(l);
                if (text.Trim().Length == 0) continue;
                var p = Prefix(l);
                int ws = text.Length - text.TrimStart().Length;
                if (allCommented)
                {
                    int len = p.Length + (text.Length > ws + p.Length && text[ws + p.Length] == ' ' ? 1 : 0);
                    Document.Remove(l.Offset + ws, len);
                }
                else Document.Insert(l.Offset + ws, p + " ");
            }
        }
    }

    public string WordAtCaret() => WordAt(CaretOffset);

    public string WordAt(int offset)
    {
        if (Document.TextLength == 0) return "";
        offset = Math.Clamp(offset, 0, Document.TextLength);
        int s = offset, e = offset;
        static bool W(char c) => char.IsLetterOrDigit(c) || c is '_' or ':' or '#';
        while (s > 0 && W(Document.GetCharAt(s - 1))) s--;
        while (e < Document.TextLength && W(Document.GetCharAt(e))) e++;
        return Document.GetText(s, e - s).Trim(':');
    }

    public string? SectionAtCaret()
    {
        var s = Cache.SectionOf(TextArea.Caret.Line);
        return s == "#header" ? null : s;
    }

    // --- Vervollständigung
    private void OnTextEntering(object sender, TextCompositionEventArgs e)
    {
        if (_completion != null && e.Text.Length > 0 && !char.IsLetterOrDigit(e.Text[0]) && e.Text[0] != '_')
            _completion.CompletionList.RequestInsertion(e);
    }

    private void OnTextEntered(object sender, TextCompositionEventArgs e)
    {
        if (!AutoComplete || _completion != null || e.Text.Length != 1) return;
        char c = e.Text[0];
        var line = Document.GetLineByOffset(CaretOffset);
        int col = CaretOffset - line.Offset;
        bool atWordStart = char.IsLetter(c) && (col == 1 || !char.IsLetterOrDigit(Document.GetCharAt(CaretOffset - 2)));
        if (c == '{' || c == '[' && col == 1 || atWordStart && !LineStateCache.IsCode(Cache.SectionOf(line.LineNumber)))
            ShowCompletion(true);
    }

    public void ShowCompletion(bool auto = false)
    {
        var (items, start) = CompletionProvider.Get(Document, CaretOffset, Cache);
        if (items.Count == 0) return;
        _completion = new CompletionWindow(TextArea) { StartOffset = start, CloseWhenCaretAtBeginning = true, Width = 300 };
        foreach (var i in items.OrderBy(i => i.Text, StringComparer.OrdinalIgnoreCase)) _completion.CompletionList.CompletionData.Add(i);
        _completion.Closed += (_, _) => _completion = null;
        _completion.Show();
        var prefix = Document.GetText(start, CaretOffset - start);
        if (prefix.Length > 0) _completion.CompletionList.SelectItem(prefix);
        if (auto && _completion.CompletionList.ListBox?.Items.Count == 0) _completion.Close();
    }

    // --- Tasten
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        if (e.Key == Key.Space && mods == ModifierKeys.Control) { ShowCompletion(); e.Handled = true; return; }
        if (mods.HasFlag(ModifierKeys.Control) && e.Key is >= Key.D0 and <= Key.D9)
        {
            int d = e.Key - Key.D0;
            if (mods.HasFlag(ModifierKeys.Shift)) ToggleBookmark(d); else GotoBookmark(d);
            e.Handled = true;
        }
    }

    [GeneratedRegex(@"^\s*#\s*include\s+[""<]([^"">]+)["">]", RegexOptions.IgnoreCase)]
    private static partial Regex IncludeRx();

    public string? IncludeAtLine(int line1)
    {
        var m = IncludeRx().Match(Document.GetText(Document.GetLineByNumber(line1)));
        return m.Success ? m.Groups[1].Value : null;
    }

    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        var pos = GetPositionFromPoint(e.GetPosition(this));
        if (pos == null) return;
        if (IncludeAtLine(pos.Value.Line) is { } inc) { IncludeRequested?.Invoke(inc); e.Handled = true; }
    }

    private void OnMouseHover(object sender, MouseEventArgs e)
    {
        var pos = GetPositionFromPoint(e.GetPosition(this));
        if (pos == null) return;
        int off = Document.GetOffset(pos.Value.Location);
        var d = Diagnostics.FirstOrDefault(x => off >= x.Offset && off <= x.Offset + x.Length);
        string? text = d?.Message;
        if (text == null && HoverText?.Invoke(off) is { } h) text = h;
        if (text == null) return;
        _toolTip ??= new ToolTip { Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse };
        _toolTip.PlacementTarget = this;
        _toolTip.Content = text;
        _toolTip.IsOpen = true;
        e.Handled = true;
    }

    /// <summary>Zusätzlicher Hover-Text (z. B. Wert einer Konstante beim Debuggen).</summary>
    public Func<int, string?>? HoverText { get; set; }
}
