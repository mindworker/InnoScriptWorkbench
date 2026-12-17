namespace ScriptWorkbench.Core.Model;

public enum LineKind
{
    Blank,
    Comment,
    Preprocessor,
    SectionHeader,
    Directive,   // Name=Value ([Setup], [LangOptions], [Messages], [CustomMessages])
    Entry,       // Param: Value; ...
    Code,        // Zeile in [Code]
    Other,       // Text außerhalb eines Abschnitts
}

public sealed class ScriptLine
{
    public required int Index { get; init; }
    public required int Offset { get; init; }
    public required string Text { get; init; }
    public required string Eol { get; init; }
    public required LineKind Kind { get; init; }
    /// <summary>Name des Abschnitts (ohne Klammern), in dem die Zeile steht; null vor dem ersten Abschnitt.</summary>
    public string? Section { get; init; }
    public int Length => Text.Length;
    public int EndOffset => Offset + Text.Length;
    public int FullLength => Text.Length + Eol.Length;
}

public sealed class ScriptSection
{
    public required string Name { get; init; }
    public required int HeaderLine { get; init; }
    /// <summary>Erste Zeile nach dem Kopf.</summary>
    public int FirstLine => HeaderLine + 1;
    /// <summary>Exklusives Ende (Kopf des nächsten Abschnitts oder Zeilenanzahl).</summary>
    public required int EndLine { get; init; }
}

/// <summary>Unveränderliche, zeilengenaue Sicht auf einen Skripttext.</summary>
public sealed class ScriptModel
{
    public static readonly string[] DirectiveSections = ["Setup", "LangOptions", "Messages", "CustomMessages"];
    public static readonly string[] EntrySections =
        ["Types", "Components", "Tasks", "Dirs", "Files", "Icons", "INI", "InstallDelete", "UninstallDelete",
         "Languages", "Registry", "Run", "UninstallRun", "ISSigKeys", "PreCompile", "PostCompile"];

    /// <summary>Kanonische Reihenfolge der Abschnitte beim Neuanlegen.</summary>
    public static readonly string[] CanonicalOrder =
        ["Setup", "LangOptions", "Languages", "Messages", "CustomMessages", "Types", "Components", "Tasks",
         "Dirs", "Files", "Icons", "INI", "InstallDelete", "UninstallDelete", "Registry", "Run", "UninstallRun",
         "ISSigKeys", "PreCompile", "PostCompile", "Code"];

    public string Text { get; }
    public IReadOnlyList<ScriptLine> Lines { get; }
    public IReadOnlyList<ScriptSection> Sections { get; }
    public string DefaultEol { get; }

    private ScriptModel(string text, List<ScriptLine> lines, List<ScriptSection> sections, string eol)
    {
        Text = text; Lines = lines; Sections = sections; DefaultEol = eol;
    }

    public static bool IsDirectiveSection(string? name) => name != null && DirectiveSections.Contains(name, StringComparer.OrdinalIgnoreCase);
    public static bool IsEntrySection(string? name) => name != null && EntrySections.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static bool TryGetSectionHeader(string line, out string name)
    {
        var t = line.Trim();
        if (t.Length >= 3 && t[0] == '[' && t[^1] == ']' && t.IndexOf(']') == t.Length - 1)
        {
            name = t[1..^1].Trim();
            return name.Length > 0;
        }
        name = "";
        return false;
    }

    public static ScriptModel Parse(string text)
    {
        var raw = SplitLines(text);
        var lines = new List<ScriptLine>(raw.Count);
        var sections = new List<ScriptSection>();
        string? current = null; int headerLine = -1;
        int crlf = 0, lf = 0;
        bool inCode = false;
        foreach (var (offset, lineText, eol) in raw)
        {
            if (eol == "\r\n") crlf++; else if (eol == "\n") lf++;
            int index = lines.Count;
            LineKind kind;
            var trimmed = lineText.TrimStart();
            if (TryGetSectionHeader(lineText, out var secName) && !trimmed.StartsWith("[#", StringComparison.Ordinal))
            {
                if (current != null) sections.Add(new ScriptSection { Name = current, HeaderLine = headerLine, EndLine = index });
                current = secName; headerLine = index; kind = LineKind.SectionHeader;
                inCode = secName.Equals("Code", StringComparison.OrdinalIgnoreCase);
            }
            else if (trimmed.Length == 0) kind = LineKind.Blank;
            else if (trimmed.StartsWith('#')) kind = LineKind.Preprocessor;
            else if (inCode) kind = LineKind.Code;
            else if (trimmed.StartsWith(';') || trimmed.StartsWith("//", StringComparison.Ordinal)) kind = LineKind.Comment;
            else if (current == null) kind = LineKind.Other;
            else if (IsDirectiveSection(current)) kind = trimmed.Contains('=') ? LineKind.Directive : LineKind.Other;
            else if (IsEntrySection(current)) kind = LineKind.Entry;
            else kind = trimmed.Contains('=') && !trimmed.Contains(':') ? LineKind.Directive : LineKind.Entry;
            lines.Add(new ScriptLine { Index = index, Offset = offset, Text = lineText, Eol = eol, Kind = kind, Section = kind == LineKind.SectionHeader ? secName : current });
        }
        if (current != null) sections.Add(new ScriptSection { Name = current, HeaderLine = headerLine, EndLine = lines.Count });
        return new ScriptModel(text, lines, sections, lf > crlf ? "\n" : "\r\n");
    }

    /// <summary>Zerlegt Text in Zeilen. Die letzte Zeile hat ein leeres Zeilenende. Ein Text mit abschließendem Umbruch endet mit einer leeren Zeile.</summary>
    public static List<(int Offset, string Text, string Eol)> SplitLines(string text)
    {
        var result = new List<(int, string, string)>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r' || c == '\n')
            {
                string eol = c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? "\r\n" : c.ToString();
                result.Add((start, text[start..i], eol));
                i += eol.Length - 1;
                start = i + 1;
            }
        }
        result.Add((start, text[start..], ""));
        return result;
    }

    public IEnumerable<ScriptSection> FindSections(string name) =>
        Sections.Where(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public ScriptSection? FindSection(string name) => FindSections(name).FirstOrDefault();

    public IEnumerable<ScriptLine> LinesOf(ScriptSection s)
    {
        for (int i = s.FirstLine; i < s.EndLine; i++) yield return Lines[i];
    }

    /// <summary>Alle Zeilen aller Vorkommen eines Abschnitts (ohne Kopfzeilen).</summary>
    public IEnumerable<ScriptLine> LinesOfSection(string name) => FindSections(name).SelectMany(LinesOf);

    public int LineAtOffset(int offset)
    {
        int lo = 0, hi = Lines.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (Lines[mid].Offset <= offset) lo = mid; else hi = mid - 1;
        }
        return lo;
    }

    /// <summary>Liefert den Wert einer Direktive (letzte Zuweisung gewinnt, wie im Compiler).</summary>
    public string? GetDirective(string section, string key)
    {
        string? value = null;
        foreach (var l in LinesOfSection(section))
            if (l.Kind == LineKind.Directive && DirectiveLine.TryParse(l.Text, out var d) && d.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                value = d.Value;
        return value;
    }

    public IEnumerable<(ScriptLine Line, Entry Entry)> Entries(string section)
    {
        foreach (var l in LinesOfSection(section))
            if (l.Kind == LineKind.Entry) yield return (l, Entry.Parse(l.Text));
    }

    public IEnumerable<string> EntryNames(string section) =>
        Entries(section).Select(e => e.Entry.Get("Name")).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!)
            .Distinct(StringComparer.OrdinalIgnoreCase);
}
