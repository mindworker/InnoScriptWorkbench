using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Rendering;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Core.Schema;
using ScriptWorkbench.Core.Validation;

namespace ScriptWorkbench.Editor;

/// <summary>Faltung: Abschnitte und Pascal-Blöcke (begin/end, try, case, record).</summary>
public sealed partial class ScriptFoldingStrategy
{
    [GeneratedRegex(@"\b(begin|try|case|record|end|repeat|until)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BlockWord();

    public void Update(FoldingManager mgr, TextDocument doc, LineStateCache cache)
    {
        var list = new List<NewFolding>();
        int? secStart = null; string? secName = null;
        var stack = new Stack<int>();
        for (int i = 1; i <= doc.LineCount; i++)
        {
            var line = doc.GetLineByNumber(i);
            var sec = cache.SectionOf(i);
            if (sec == "#header")
            {
                if (secStart != null) AddSection(list, doc, secStart.Value, i - 1, secName);
                secStart = i; secName = doc.GetText(line).Trim();
                stack.Clear();
                continue;
            }
            if (LineStateCache.IsCode(sec) && cache.CommentAtStart(i) == 0)
            {
                var text = StripPascalNoise(doc.GetText(line));
                foreach (Match m in BlockWord().Matches(text))
                {
                    var w = m.Value.ToLowerInvariant();
                    if (w is "begin" or "try" or "case" or "record" or "repeat") stack.Push(line.Offset + m.Index);
                    else if (stack.Count > 0)
                    {
                        int start = stack.Pop();
                        int end = line.Offset + m.Index + m.Length;
                        if (doc.GetLineByOffset(start).LineNumber != i)
                            list.Add(new NewFolding(doc.GetLineByOffset(start).EndOffset, end) { Name = "…" });
                    }
                }
            }
        }
        if (secStart != null) AddSection(list, doc, secStart.Value, doc.LineCount, secName);
        list.Sort((a, b) => a.StartOffset.CompareTo(b.StartOffset));
        mgr.UpdateFoldings(list, -1);
    }

    private static string StripPascalNoise(string s)
    {
        s = Regex.Replace(s, "'[^']*'", m => new string(' ', m.Length));
        int c = s.IndexOf("//", StringComparison.Ordinal);
        if (c >= 0) s = s[..c];
        s = Regex.Replace(s, @"\{[^}]*\}|\(\*.*?\*\)", m => new string(' ', m.Length));
        return s;
    }

    private static void AddSection(List<NewFolding> list, TextDocument doc, int startLine, int endLine, string? name)
    {
        while (endLine > startLine && doc.GetText(doc.GetLineByNumber(endLine)).Trim().Length == 0) endLine--;
        if (endLine <= startLine) return;
        list.Add(new NewFolding(doc.GetLineByNumber(startLine).EndOffset, doc.GetLineByNumber(endLine).EndOffset) { Name = "…" });
    }
}

/// <summary>Eintrag in der Vervollständigungsliste.</summary>
public sealed class CompletionItem : ICompletionData
{
    public CompletionItem(string text, string kind, string? insert = null) { Text = text; Description = L(kind); _insert = insert ?? text; }
    private readonly string _insert;
    public System.Windows.Media.ImageSource? Image => null;
    public string Text { get; }
    public object Content => Text;
    public object Description { get; }
    public double Priority => 0;
    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs e) =>
        textArea.Document.Replace(completionSegment, _insert);
}

public static class CompletionProvider
{
    /// <summary>Ermittelt die Vorschläge an der Cursorposition und den Beginn des Worts.</summary>
    public static (List<CompletionItem> Items, int WordStart) Get(TextDocument doc, int caret, LineStateCache cache)
    {
        var schema = InnoSchema.Instance;
        var line = doc.GetLineByOffset(caret);
        var before = doc.GetText(line.Offset, caret - line.Offset);
        var sec = cache.SectionOf(line.LineNumber);
        int ws = caret;
        while (ws > line.Offset && (char.IsLetterOrDigit(doc.GetCharAt(ws - 1)) || doc.GetCharAt(ws - 1) is '_' or '.')) ws--;
        var items = new List<CompletionItem>();

        // Konstante nach "{"
        if (ws > line.Offset && doc.GetCharAt(ws - 1) == '{')
        {
            items.AddRange(schema.Constants.Select(c => new CompletionItem(c, "Constant", c + "}")));
            items.AddRange(new[] { "cm:", "code:", "drive:", "ini:", "param:", "reg:", "#" }.Select(c => new CompletionItem(c, "Constant")));
            return (items, ws);
        }
        if (before.TrimStart().StartsWith('[') && !before.Contains(']'))
        {
            int b = line.Offset + before.IndexOf('[') + 1;
            items.AddRange(InnoSchema.AllSectionNames.Select(n => new CompletionItem(n, "Section", n + "]")));
            return (items, b);
        }
        if (sec == null || sec == "#header" || LineStateCache.IsCode(sec)) return (items, ws);
        if (sec.Equals("Setup", StringComparison.OrdinalIgnoreCase))
        {
            int eq = before.IndexOf('=');
            if (eq < 0) items.AddRange(schema.Directives.Values.Where(d => !d.Obsolete).Select(d => new CompletionItem(d.Name, "Directive", d.Name + "=")));
            else if (schema.Directive(before[..eq].Trim()) is { } d) items.AddRange(d.Values.Select(v => new CompletionItem(v, L("Value"))));
            return (items, ws);
        }
        if (sec.Equals("LangOptions", StringComparison.OrdinalIgnoreCase))
        {
            if (!before.Contains('=')) items.AddRange(schema.LangOptions.Select(n => new CompletionItem(n, "Language option", n + "=")));
            return (items, ws);
        }
        if (sec.Equals("Messages", StringComparison.OrdinalIgnoreCase))
        {
            if (!before.Contains('=')) items.AddRange(schema.Messages.Select(m => new CompletionItem(m.Id, "Message", m.Id + "=")));
            return (items, ws);
        }
        if (schema.Section(sec) is { } si)
        {
            // Innerhalb eines Parameterwerts?
            int lastSemi = before.LastIndexOf(';');
            var seg = before[(lastSemi + 1)..];
            int colon = seg.IndexOf(':');
            if (colon < 0)
                items.AddRange(si.Params.Select(p => new CompletionItem(p.Name, p.Required ? "Parameter (required)" : "Parameters", p.Name + ": ")));
            else
            {
                var pname = seg[..colon].Trim();
                if (si.Param(pname) is { } pi)
                {
                    if (pi.Name.Equals("Flags", StringComparison.OrdinalIgnoreCase)) items.AddRange(pi.Flags.Select(f => new CompletionItem(f, "Flag")));
                    else items.AddRange(pi.Values.Select(v => new CompletionItem(v, L("Value"))));
                }
            }
        }
        return (items, ws);
    }
}

/// <summary>Rand für Haltepunkte, Lesezeichen und den aktuellen Debug-Schritt.</summary>
public sealed class MarkerMargin : AbstractMargin
{
    private readonly ScriptEditor _editor;
    public MarkerMargin(ScriptEditor editor) { _editor = editor; Cursor = Cursors.Arrow; }

    protected override Size MeasureOverride(Size availableSize) => new(18, 0);

    protected override void OnTextViewChanged(TextView? oldTextView, TextView? newTextView)
    {
        if (oldTextView != null) oldTextView.VisualLinesChanged -= Redraw;
        base.OnTextViewChanged(oldTextView, newTextView);
        if (newTextView != null) newTextView.VisualLinesChanged += Redraw;
    }

    private void Redraw(object? s, EventArgs e) => InvalidateVisual();

    private static readonly Brush BpBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xC4, 0x36, 0x2B)));
    private static readonly Brush BpNoCode = Freeze(new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xB8)));
    private static readonly Brush StepBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xD9, 0x9A, 0x1E)));
    private static readonly Brush BookBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x3C, 0x54, 0x68)));
    private static readonly Brush DotBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32)));
    private static Brush Freeze(Brush b) { b.Freeze(); return b; }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var tv = TextView;
        if (tv is not { VisualLinesValid: true }) return;
        var tf = new Typeface("Segoe UI");
        foreach (var vl in tv.VisualLines)
        {
            int ln = vl.FirstDocumentLine.LineNumber - 1;
            double y = vl.VisualTop - tv.VerticalOffset;
            double h = vl.Height;
            double cy = y + h / 2;
            if (_editor.HasCodeAt?.Invoke(ln) == true && !_editor.Breakpoints.Contains(ln))
                dc.DrawEllipse(DotBrush, null, new Point(9, cy), 1.8, 1.8);
            if (_editor.Breakpoints.Contains(ln))
                dc.DrawEllipse(_editor.HasCodeAt == null || _editor.HasCodeAt(ln) ? BpBrush : BpNoCode, null, new Point(9, cy), 5.5, 5.5);
            foreach (var (key, bl) in _editor.Bookmarks)
            {
                if (bl != ln) continue;
                var ft = new FormattedText(key.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 10, Brushes.White, 1.0);
                dc.DrawRoundedRectangle(BookBrush, null, new Rect(2, cy - 7, 13, 14), 2, 2);
                dc.DrawText(ft, new Point(8.5 - ft.Width / 2, cy - ft.Height / 2));
            }
            if (_editor.DebugLine == ln)
            {
                var g = new StreamGeometry();
                using (var c = g.Open()) { c.BeginFigure(new Point(4, cy - 5), true, true); c.LineTo(new Point(15, cy), true, false); c.LineTo(new Point(4, cy + 5), true, false); }
                dc.DrawGeometry(StepBrush, new Pen(Brushes.White, 1), g);
            }
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var tv = TextView;
        if (tv == null) return;
        var pos = tv.GetPositionFloor(e.GetPosition(tv) + tv.ScrollOffset);
        if (pos == null) return;
        _editor.ToggleBreakpoint(pos.Value.Line - 1);
        e.Handled = true;
    }
}

/// <summary>Hintergründe: aktuelle Debug-Zeile, Haltepunkt-Zeilen, Fehlerzeile; Wellenlinien für Befunde.</summary>
public sealed class LineHighlighter : IBackgroundRenderer
{
    private readonly ScriptEditor _editor;
    public LineHighlighter(ScriptEditor e) { _editor = e; }
    public KnownLayer Layer => KnownLayer.Background;

    private static readonly Brush DebugBg = Freeze(new SolidColorBrush(Color.FromArgb(0x55, 0xD9, 0x9A, 0x1E)));
    private static readonly Brush BpBg = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0xC4, 0x36, 0x2B)));
    private static readonly Brush ErrBg = Freeze(new SolidColorBrush(Color.FromArgb(0x45, 0xC4, 0x36, 0x2B)));
    private static readonly Pen ErrPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0xC4, 0x36, 0x2B)), 1));
    private static readonly Pen WarnPen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0xD9, 0x9A, 0x1E)), 1));
    private static Brush Freeze(Brush b) { b.Freeze(); return b; }
    private static Pen FreezePen(Pen p) { p.Freeze(); return p; }

    public void Draw(TextView tv, DrawingContext dc)
    {
        if (!tv.VisualLinesValid) return;
        var doc = tv.Document;
        foreach (var vl in tv.VisualLines)
        {
            int ln = vl.FirstDocumentLine.LineNumber - 1;
            Brush? bg = _editor.DebugLine == ln ? DebugBg : _editor.ErrorLine == ln ? ErrBg : _editor.Breakpoints.Contains(ln) ? BpBg : null;
            if (bg == null) continue;
            double y = vl.VisualTop - tv.VerticalOffset;
            dc.DrawRectangle(bg, null, new Rect(0, y, tv.ActualWidth, vl.Height));
        }
        if (!_editor.ShowDiagnostics || doc == null) return;
        int first = tv.VisualLines[0].FirstDocumentLine.Offset, last = tv.VisualLines[^1].LastDocumentLine.EndOffset;
        foreach (var d in _editor.Diagnostics)
        {
            if (d.Offset > last || d.Offset + d.Length < first || d.Offset + d.Length > doc.TextLength) continue;
            var seg = new TextSegment { StartOffset = d.Offset, Length = Math.Max(1, d.Length) };
            foreach (var r in BackgroundGeometryBuilder.GetRectsForSegment(tv, seg))
                DrawWave(dc, r.BottomLeft, r.Right, d.Severity == DiagnosticSeverity.Error ? ErrPen : WarnPen);
        }
    }

    private static void DrawWave(DrawingContext dc, Point start, double right, Pen pen)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(start.X, start.Y - 1), false, false);
            bool up = true;
            for (double x = start.X + 2; x <= right; x += 2, up = !up) c.LineTo(new Point(x, start.Y - (up ? 3 : 1)), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }
}
