using System.Text;

namespace ScriptWorkbench.Core.Model;

/// <summary>Eine Textänderung bezogen auf den Ausgangstext.</summary>
public readonly record struct TextChange(int Offset, int Length, string Text, int Sequence);

/// <summary>
/// Sammelt zeilenweise Änderungen an einem <see cref="ScriptModel"/>. Alle Angaben beziehen sich auf das
/// Ausgangsmodell; <see cref="GetOrderedChanges"/> liefert die Änderungen in der Reihenfolge, in der sie
/// nacheinander angewendet werden können (absteigender Offset).
/// </summary>
public sealed class ScriptEdit
{
    private readonly ScriptModel _m;
    private readonly List<TextChange> _changes = new();
    private int _seq;

    public ScriptEdit(ScriptModel model) { _m = model; }

    public ScriptModel Model => _m;
    public bool IsEmpty => _changes.Count == 0;
    private string Eol => _m.DefaultEol;

    public void ReplaceLine(int line, string newText)
    {
        var l = _m.Lines[line];
        if (l.Text == newText) return;
        _changes.Add(new TextChange(l.Offset, l.Length, newText, _seq++));
    }

    public void DeleteLine(int line)
    {
        var l = _m.Lines[line];
        if (l.Eol.Length > 0)
            _changes.Add(new TextChange(l.Offset, l.FullLength, "", _seq++));
        else if (line > 0)
        {
            // letzte Zeile: vorhergehenden Umbruch mit entfernen
            var prev = _m.Lines[line - 1];
            _changes.Add(new TextChange(prev.EndOffset, prev.Eol.Length + l.Length, "", _seq++));
        }
        else _changes.Add(new TextChange(0, l.Length, "", _seq++));
    }

    /// <summary>Fügt Zeilen vor der angegebenen Zeile ein (line == Lines.Count hängt ans Ende an).</summary>
    public void InsertLinesBefore(int line, IEnumerable<string> lines)
    {
        var list = lines.ToList();
        if (list.Count == 0) return;
        if (line < _m.Lines.Count)
        {
            var sb = new StringBuilder();
            foreach (var s in list) sb.Append(s).Append(Eol);
            _changes.Add(new TextChange(_m.Lines[line].Offset, 0, sb.ToString(), _seq++));
        }
        else AppendAtEnd(list);
    }

    private void AppendAtEnd(List<string> list)
    {
        var last = _m.Lines[^1];
        var sb = new StringBuilder();
        if (last.Text.Length > 0) sb.Append(Eol);
        for (int i = 0; i < list.Count; i++)
        {
            sb.Append(list[i]);
            if (i < list.Count - 1 || last.Text.Length == 0) sb.Append(Eol);
        }
        _changes.Add(new TextChange(_m.Text.Length, 0, sb.ToString(), _seq++));
    }

    /// <summary>Hängt Zeilen am Ende des (letzten Vorkommens des) Abschnitts an und legt ihn bei Bedarf an.</summary>
    public void AppendToSection(string section, IEnumerable<string> lines)
    {
        var list = lines.ToList();
        if (list.Count == 0) return;
        var sec = _m.FindSections(section).LastOrDefault();
        if (sec != null)
        {
            int insertAt = sec.EndLine;
            // hinter die letzte nicht-leere Zeile
            while (insertAt - 1 > sec.HeaderLine && _m.Lines[insertAt - 1].Kind == LineKind.Blank) insertAt--;
            InsertLinesBefore(insertAt, list);
            return;
        }
        CreateSection(section, list);
    }

    /// <summary>Legt einen neuen Abschnitt an der kanonischen Position an.</summary>
    public void CreateSection(string section, IReadOnlyList<string> lines)
    {
        var header = "[" + section + "]";
        int order = Array.FindIndex(ScriptModel.CanonicalOrder, s => s.Equals(section, StringComparison.OrdinalIgnoreCase));
        ScriptSection? before = null;
        if (order >= 0)
        {
            before = _m.Sections
                .Where(s => Array.FindIndex(ScriptModel.CanonicalOrder, c => c.Equals(s.Name, StringComparison.OrdinalIgnoreCase)) > order)
                .OrderBy(s => s.HeaderLine).FirstOrDefault();
        }
        var block = new List<string> { header };
        block.AddRange(lines);
        if (before != null)
        {
            block.Add("");
            InsertLinesBefore(before.HeaderLine, block);
        }
        else
        {
            bool needsBlank = _m.Lines.Any(l => l.Text.Trim().Length > 0) && _m.Lines.Count > 0
                && !(_m.Lines[^1].Text.Length == 0 && _m.Lines.Count >= 2 && _m.Lines[^2].Text.Trim().Length == 0);
            if (needsBlank) block.Insert(0, "");
            AppendAtEnd(block);
        }
    }

    /// <summary>Setzt eine Direktive; null oder leerer Wert entfernt alle Zuweisungen.</summary>
    public void SetDirective(string section, string key, string? value)
    {
        var matches = _m.LinesOfSection(section)
            .Where(l => l.Kind == LineKind.Directive && DirectiveLine.TryParse(l.Text, out var d) && d.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (string.IsNullOrEmpty(value))
        {
            foreach (var l in matches) DeleteLine(l.Index);
            return;
        }
        if (matches.Count > 0)
        {
            var last = matches[^1];
            DirectiveLine.TryParse(last.Text, out var d);
            var indent = last.Text[..(last.Text.Length - last.Text.TrimStart().Length)];
            ReplaceLine(last.Index, indent + DirectiveLine.Format(d.Key, value));
            foreach (var l in matches.Take(matches.Count - 1)) DeleteLine(l.Index);
            return;
        }
        AppendToSection(section, [DirectiveLine.Format(key, value)]);
    }

    public IReadOnlyList<TextChange> GetOrderedChanges() =>
        _changes.OrderByDescending(c => c.Offset)
            .ThenByDescending(c => c.Length > 0 ? 1 : 0) // erst ersetzen/löschen, dann einfügen
            .ThenByDescending(c => c.Sequence)           // spätere Einfügungen zuerst → Reihenfolge bleibt erhalten
            .ToList();

    public string Apply()
    {
        var sb = new StringBuilder(_m.Text);
        foreach (var c in GetOrderedChanges())
        {
            sb.Remove(c.Offset, c.Length);
            sb.Insert(c.Offset, c.Text);
        }
        return sb.ToString();
    }
}
