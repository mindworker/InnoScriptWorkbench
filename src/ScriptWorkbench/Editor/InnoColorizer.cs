using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Core.Settings;

namespace ScriptWorkbench.Editor;

/// <summary>Zeilenzustand für die Hervorhebung: Abschnitt und offener Pascal-Kommentar am Zeilenanfang.</summary>
public sealed class LineStateCache
{
    private readonly TextDocument _doc;
    private string?[] _section = [];
    private byte[] _commentAtStart = []; // 0 = keiner, 1 = { }, 2 = (* *)
    private bool _dirty = true;

    public LineStateCache(TextDocument doc)
    {
        _doc = doc;
        _doc.Changed += (_, _) => _dirty = true;
    }

    public event Action? Invalidated;

    private void Ensure()
    {
        if (!_dirty) return;
        _dirty = false;
        int n = _doc.LineCount;
        _section = new string?[n + 1];
        _commentAtStart = new byte[n + 1];
        string? sec = null;
        byte comment = 0;
        for (int i = 1; i <= n; i++)
        {
            var line = _doc.GetLineByNumber(i);
            var text = _doc.GetText(line);
            if (comment == 0 && ScriptModel.TryGetSectionHeader(text, out var name)) { sec = name; _section[i] = "#header"; _commentAtStart[i] = 0; continue; }
            _section[i] = sec;
            _commentAtStart[i] = comment;
            if (IsCode(sec)) comment = PascalLexer.CommentStateAfter(text, comment);
        }
        Invalidated?.Invoke();
    }

    public static bool IsCode(string? sec) => sec != null && sec.Equals("Code", StringComparison.OrdinalIgnoreCase);

    public string? SectionOf(int lineNumber) { Ensure(); return lineNumber < _section.Length ? _section[lineNumber] : null; }
    public byte CommentAtStart(int lineNumber) { Ensure(); return lineNumber < _commentAtStart.Length ? _commentAtStart[lineNumber] : (byte)0; }
}

public enum TokenKind { Default, Section, Directive, Parameter, String, Constant, Flag, Comment, Preprocessor, Number, Keyword, Symbol, PascalDirective }

public readonly record struct Token(int Start, int Length, TokenKind Kind);

public static class PascalLexer
{
    public static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "and","array","as","begin","case","const","div","do","downto","else","end","except","external","finally","for","forward",
        "function","goto","if","in","is","label","mod","nil","not","of","or","out","procedure","program","record","repeat","set",
        "shl","shr","then","to","try","type","until","uses","var","while","with","xor","break","continue","exit","result","true","false",
        "string","integer","boolean","cardinal","longint","int64","extended","double","single","char","variant","ansistring",
        "widestring","unicodestring","pchar","pansichar","byte","word","dword","interface","class","property","event","stdcall","cdecl","delayload","loadwithalteredsearchpath",
    };

    public static byte CommentStateAfter(string text, byte state)
    {
        int i = 0;
        while (i < text.Length)
        {
            if (state == 1) { int e = text.IndexOf('}', i); if (e < 0) return 1; state = 0; i = e + 1; continue; }
            if (state == 2) { int e = text.IndexOf("*)", i, StringComparison.Ordinal); if (e < 0) return 2; state = 0; i = e + 2; continue; }
            char c = text[i];
            if (c == '\'') { int e = text.IndexOf('\'', i + 1); i = e < 0 ? text.Length : e + 1; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') return 0;
            if (c == '{') { state = 1; i++; continue; }
            if (c == '(' && i + 1 < text.Length && text[i + 1] == '*') { state = 2; i += 2; continue; }
            i++;
        }
        return state;
    }

    public static IEnumerable<Token> Tokenize(string text, byte state)
    {
        int i = 0;
        while (i < text.Length)
        {
            int s = i;
            if (state != 0)
            {
                string end = state == 1 ? "}" : "*)";
                int e = text.IndexOf(end, i, StringComparison.Ordinal);
                i = e < 0 ? text.Length : e + end.Length;
                state = 0;
                yield return new Token(s, i - s, TokenKind.Comment);
                continue;
            }
            char c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') { yield return new Token(i, text.Length - i, TokenKind.Comment); yield break; }
            if (c == '{')
            {
                bool directive = i + 1 < text.Length && text[i + 1] == '$';
                int e = text.IndexOf('}', i);
                i = e < 0 ? text.Length : e + 1;
                yield return new Token(s, i - s, directive ? TokenKind.PascalDirective : TokenKind.Comment);
                continue;
            }
            if (c == '(' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int e = text.IndexOf("*)", i + 2, StringComparison.Ordinal);
                i = e < 0 ? text.Length : e + 2;
                yield return new Token(s, i - s, TokenKind.Comment);
                continue;
            }
            if (c == '\'' || c == '#')
            {
                while (i < text.Length && (text[i] == '\'' || text[i] == '#'))
                {
                    if (text[i] == '#') { i++; while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '$')) i++; }
                    else { int e = text.IndexOf('\'', i + 1); i = e < 0 ? text.Length : e + 1; }
                }
                yield return new Token(s, i - s, TokenKind.String);
                continue;
            }
            if (char.IsDigit(c) || (c == '$' && i + 1 < text.Length && Uri.IsHexDigit(text[i + 1])))
            {
                i++;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '.')) i++;
                yield return new Token(s, i - s, TokenKind.Number);
                continue;
            }
            if (char.IsLetter(c) || c == '_')
            {
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                if (Keywords.Contains(text[s..i])) yield return new Token(s, i - s, TokenKind.Keyword);
                continue;
            }
            if (!char.IsWhiteSpace(c)) { i++; yield return new Token(s, 1, TokenKind.Symbol); continue; }
            i++;
        }
    }
}

public static class InnoLexer
{
    public static IEnumerable<Token> Tokenize(string text, string? section)
    {
        int ws = 0;
        while (ws < text.Length && char.IsWhiteSpace(text[ws])) ws++;
        if (ws >= text.Length) yield break;
        if (text[ws] == ';' || text.AsSpan(ws).StartsWith("//")) { yield return new Token(ws, text.Length - ws, TokenKind.Comment); yield break; }
        if (text[ws] == '#') { yield return new Token(ws, text.Length - ws, TokenKind.Preprocessor); yield break; }
        if (section == "#header") { yield return new Token(ws, text.TrimEnd().Length - ws, TokenKind.Section); yield break; }
        if (section == null) yield break;

        if (ScriptModel.IsDirectiveSection(section) || !text.Contains(':'))
        {
            int eq = text.IndexOf('=');
            if (eq > 0)
            {
                yield return new Token(ws, eq - ws, TokenKind.Directive);
                foreach (var t in Values(text, eq + 1, text.Length, false)) yield return t;
            }
            yield break;
        }
        // Eintragszeile: Name: Wert; Name: Wert
        int i = ws;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            int nameStart = i;
            while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
            if (i < text.Length && text[i] == ':' && i > nameStart)
            {
                var name = text[nameStart..i];
                yield return new Token(nameStart, i - nameStart, TokenKind.Parameter);
                i++;
                int vs = i;
                int ve = FindParamEnd(text, i);
                bool isFlags = name.Equals("Flags", StringComparison.OrdinalIgnoreCase);
                foreach (var t in Values(text, vs, ve, isFlags)) yield return t;
                i = ve + 1;
            }
            else
            {
                int ve = FindParamEnd(text, i);
                i = ve + 1;
            }
        }
    }

    private static int FindParamEnd(string text, int i)
    {
        bool inQuote = false; int brace = 0; bool inSingle = false;
        for (; i < text.Length; i++)
        {
            char c = text[i];
            if (inQuote) { if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') i++; else inQuote = false; } continue; }
            if (c == '"' && brace == 0) { inQuote = true; continue; }
            if (c == '\'') { inSingle = !inSingle; continue; }
            if (c == '{') brace++;
            else if (c == '}' && brace > 0) brace--;
            else if (c == ';' && brace == 0 && !inSingle) return i;
        }
        return text.Length;
    }

    private static IEnumerable<Token> Values(string text, int start, int end, bool flags)
    {
        int i = start;
        while (i < end && char.IsWhiteSpace(text[i])) i++;
        if (i >= end) yield break;
        if (flags) { yield return new Token(i, end - i, TokenKind.Flag); yield break; }
        if (text[i] == '"') { yield return new Token(i, end - i, TokenKind.String); }
        else if (int.TryParse(text.AsSpan(i, end - i).Trim(), out _)) { yield return new Token(i, end - i, TokenKind.Number); yield break; }
        // Konstanten {..} hervorheben (überlagern den String)
        for (int k = i; k < end; k++)
        {
            if (text[k] != '{') continue;
            if (k + 1 < end && text[k + 1] == '{') { k++; continue; }
            int e = text.IndexOf('}', k);
            if (e < 0 || e >= end) break;
            yield return new Token(k, e - k + 1, TokenKind.Constant);
            k = e;
        }
    }
}

/// <summary>Färbt Inno-Teile und [Code] (Pascal) nach den Einstellungen.</summary>
public sealed class InnoColorizer : DocumentColorizingTransformer
{
    private readonly LineStateCache _cache;
    private Dictionary<TokenKind, StyleSetting> _styles = new();

    public InnoColorizer(LineStateCache cache) { _cache = cache; }
    public bool Enabled { get; set; } = true;

    public void ApplySettings(AppSettings s)
    {
        _styles = new()
        {
            [TokenKind.Section] = s.InnoStyles["Section"], [TokenKind.Directive] = s.InnoStyles["Directive"],
            [TokenKind.Parameter] = s.InnoStyles["Parameter"], [TokenKind.String] = s.InnoStyles["String"],
            [TokenKind.Constant] = s.InnoStyles["Constant"], [TokenKind.Flag] = s.InnoStyles["Flag"],
            [TokenKind.Comment] = s.InnoStyles["Comment"], [TokenKind.Preprocessor] = s.InnoStyles["Preprocessor"],
            [TokenKind.Number] = s.InnoStyles["Number"],
        };
        _pascal = new()
        {
            [TokenKind.Keyword] = s.PascalStyles["Keyword"], [TokenKind.String] = s.PascalStyles["String"],
            [TokenKind.Number] = s.PascalStyles["Number"], [TokenKind.Comment] = s.PascalStyles["Comment"],
            [TokenKind.Symbol] = s.PascalStyles["Symbol"], [TokenKind.PascalDirective] = s.PascalStyles["Directive"],
        };
        _brushCache.Clear();
    }

    private Dictionary<TokenKind, StyleSetting> _pascal = new();
    private readonly Dictionary<string, Brush> _brushCache = new();

    private Brush BrushOf(string hex)
    {
        if (_brushCache.TryGetValue(hex, out var b)) return b;
        try { b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); } catch { b = Brushes.Black; }
        b.Freeze();
        return _brushCache[hex] = b;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        if (!Enabled) return;
        var text = CurrentContext.Document.GetText(line);
        var sec = _cache.SectionOf(line.LineNumber);
        bool code = LineStateCache.IsCode(sec);
        if (code && text.TrimStart().StartsWith('#'))
        {
            Apply(line, new Token(0, text.Length, TokenKind.Preprocessor), _styles);
            return;
        }
        var tokens = code ? PascalLexer.Tokenize(text, _cache.CommentAtStart(line.LineNumber)) : InnoLexer.Tokenize(text, sec);
        var map = code ? _pascal : _styles;
        foreach (var t in tokens) Apply(line, t, map);
    }

    private void Apply(DocumentLine line, Token t, Dictionary<TokenKind, StyleSetting> map)
    {
        if (t.Length <= 0 || !map.TryGetValue(t.Kind, out var st)) return;
        int start = line.Offset + t.Start, end = Math.Min(line.EndOffset, start + t.Length);
        if (end <= start) return;
        var fg = BrushOf(st.Foreground);
        var bg = st.Background != null ? BrushOf(st.Background) : null;
        ChangeLinePart(start, end, el =>
        {
            el.TextRunProperties.SetForegroundBrush(fg);
            if (bg != null) el.TextRunProperties.SetBackgroundBrush(bg);
            var tf = el.TextRunProperties.Typeface;
            if (st.Bold || st.Italic)
                el.TextRunProperties.SetTypeface(new Typeface(tf.FontFamily, st.Italic ? FontStyles.Italic : tf.Style,
                    st.Bold ? FontWeights.Bold : tf.Weight, tf.Stretch));
            if (st.Underline) el.TextRunProperties.SetTextDecorations(TextDecorations.Underline);
        });
    }
}
