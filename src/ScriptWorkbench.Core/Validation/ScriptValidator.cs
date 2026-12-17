using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Core.Schema;

namespace ScriptWorkbench.Core.Validation;

public enum DiagnosticSeverity { Warning, Error }

/// <summary>Ein Befund im Text: absolute Offsets im Skript.</summary>
public sealed record Diagnostic(int Line, int Offset, int Length, string Message, DiagnosticSeverity Severity);

/// <summary>Einfache Syntaxprüfung gegen das Schema (unbekannte Direktiven/Parameter/Flags, Pflichtparameter, überholte Direktiven).</summary>
public static class ScriptValidator
{
    public static List<Diagnostic> Validate(ScriptModel m, InnoSchema? schema = null)
    {
        schema ??= InnoSchema.Instance;
        var list = new List<Diagnostic>();
        foreach (var line in m.Lines)
        {
            if (line.Section == null) continue;
            if (line.Kind == LineKind.SectionHeader)
            {
                if (!InnoSchema.AllSectionNames.Contains(line.Section, StringComparer.OrdinalIgnoreCase) && !line.Section.StartsWith('#'))
                    list.Add(new(line.Index, line.Offset, line.Length, LF("Unbekannter Abschnitt [{0}]", line.Section), DiagnosticSeverity.Warning));
                continue;
            }
            if (line.Text.Contains("{#")) continue; // ISPP-Ausdrücke nicht prüfen
            if (line.Kind == LineKind.Directive && (line.Section.Equals("Setup", StringComparison.OrdinalIgnoreCase)))
            {
                if (!DirectiveLine.TryParse(line.Text, out var d)) continue;
                int start = line.Offset + line.Text.IndexOf(d.Key, StringComparison.Ordinal);
                var info = schema.Directive(d.Key);
                if (info == null)
                    list.Add(new(line.Index, start, d.Key.Length, LF("Unbekannte Direktive \"{0}\"", d.Key), DiagnosticSeverity.Error));
                else if (info.Obsolete)
                    list.Add(new(line.Index, start, d.Key.Length, LF("Die Direktive \"{0}\" ist überholt", d.Key), DiagnosticSeverity.Warning));
                else if (info.IsPureBool && d.Value.Length > 0 && !IsBool(d.Value))
                    list.Add(new(line.Index, start, line.Length - (start - line.Offset), LF("\"{0}\" ist kein gültiger Wert (yes/no)", d.Value), DiagnosticSeverity.Error));
                continue;
            }
            if (line.Kind == LineKind.Directive && line.Section.Equals("LangOptions", StringComparison.OrdinalIgnoreCase))
            {
                if (!DirectiveLine.TryParse(line.Text, out var d)) continue;
                var name = d.SplitKey().Name;
                if (!schema.LangOptions.Contains(name, StringComparer.OrdinalIgnoreCase))
                    list.Add(new(line.Index, line.Offset + line.Text.IndexOf(d.Key, StringComparison.Ordinal), d.Key.Length, LF("Unbekannte Direktive \"{0}\"", name), DiagnosticSeverity.Warning));
                continue;
            }
            if (line.Kind == LineKind.Directive && line.Section.Equals("Messages", StringComparison.OrdinalIgnoreCase))
            {
                if (!DirectiveLine.TryParse(line.Text, out var d)) continue;
                var name = d.SplitKey().Name;
                if (schema.Messages.Count > 0 && schema.DefaultMessage(name) == null)
                    list.Add(new(line.Index, line.Offset + line.Text.IndexOf(d.Key, StringComparison.Ordinal), d.Key.Length, LF("Unbekannte Meldung \"{0}\"", name), DiagnosticSeverity.Warning));
                continue;
            }
            if (line.Kind != LineKind.Entry) continue;
            var sec = schema.Section(line.Section);
            if (sec == null) continue;
            var e = Entry.Parse(line.Text);
            foreach (var p in e.Params)
            {
                int pos = line.Offset + Math.Max(0, line.Text.IndexOf(p.Name + ":", StringComparison.OrdinalIgnoreCase));
                if (p.Name.Length == 0)
                {
                    list.Add(new(line.Index, line.Offset, line.Length, L("Parametername fehlt (Format \"Name: Wert\")"), DiagnosticSeverity.Error));
                    continue;
                }
                var pi = sec.Param(p.Name);
                if (pi == null)
                {
                    list.Add(new(line.Index, pos, p.Name.Length, LF("Unbekannter Parameter \"{0}\" in [{1}]", p.Name, line.Section), DiagnosticSeverity.Error));
                    continue;
                }
                if (pi.Name.Equals("Flags", StringComparison.OrdinalIgnoreCase) && pi.Flags.Count > 0)
                {
                    foreach (var f in p.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                        if (!pi.Flags.Contains(f, StringComparer.OrdinalIgnoreCase))
                        {
                            int fp = line.Text.IndexOf(f, line.Text.IndexOf(p.Name + ":", StringComparison.OrdinalIgnoreCase) + 1, StringComparison.Ordinal);
                            list.Add(new(line.Index, line.Offset + Math.Max(0, fp), f.Length, LF("Unbekanntes Flag \"{0}\"", f), DiagnosticSeverity.Error));
                        }
                }
                else if (pi.Values.Count > 0 && !pi.Name.Equals("Permissions", StringComparison.OrdinalIgnoreCase)
                         && !pi.Values.Contains(p.Value, StringComparer.OrdinalIgnoreCase))
                    list.Add(new(line.Index, pos, p.Name.Length, LF("\"{0}\" ist kein gültiger Wert für {1}", p.Value, p.Name), DiagnosticSeverity.Error));
            }
            foreach (var req in sec.Params.Where(x => x.Required))
                if (!e.Has(req.Name))
                    list.Add(new(line.Index, line.Offset, line.Length, LF("Pflichtparameter \"{0}\" fehlt", req.Name), DiagnosticSeverity.Error));
        }
        return list;
    }

    public static bool IsBool(string v) => v.ToLowerInvariant() is "yes" or "no" or "true" or "false" or "1" or "0";
}
