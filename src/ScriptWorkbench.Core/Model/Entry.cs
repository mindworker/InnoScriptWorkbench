using System.Text;

namespace ScriptWorkbench.Core.Model;

public sealed class EntryParam
{
    public EntryParam(string name, string value, bool quoted) { Name = name; Value = value; Quoted = quoted; }
    public string Name { get; set; }
    public string Value { get; set; }
    public bool Quoted { get; set; }
}

/// <summary>Ein Eintrag der Form <c>Name: Wert; Name: "Wert"</c>. Unveränderte Einträge werden wörtlich zurückgeschrieben.</summary>
public sealed class Entry
{
    /// <summary>Parameter, die üblicherweise ohne Anführungszeichen geschrieben werden.</summary>
    public static readonly HashSet<string> UnquotedParams = new(StringComparer.OrdinalIgnoreCase)
    {
        "Flags", "Components", "Tasks", "Languages", "Types", "Root", "ValueType", "Type", "Attribs", "Permissions",
        "MinVersion", "OnlyBelowVersion", "Check", "BeforeInstall", "AfterInstall", "IconIndex",
        "ExtraDiskSpaceRequired", "ExternalSize", "OnLog",
    };

    private readonly List<EntryParam> _params = new();
    private string? _original;
    private string _indent = "";

    public IReadOnlyList<EntryParam> Params => _params;
    public bool IsModified => _original == null;

    public static Entry Parse(string text)
    {
        var e = new Entry { _original = text };
        int i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
        e._indent = text[..i];
        while (i < text.Length)
        {
            while (i < text.Length && (char.IsWhiteSpace(text[i]) || text[i] == ';')) i++;
            if (i >= text.Length) break;
            int colon = text.IndexOf(':', i);
            if (colon < 0) { e._params.Add(new EntryParam("", text[i..].Trim(), false)); break; }
            string name = text[i..colon].Trim();
            i = colon + 1;
            while (i < text.Length && text[i] is ' ' or '\t') i++;
            if (i < text.Length && text[i] == '"')
            {
                var sb = new StringBuilder();
                i++;
                while (i < text.Length)
                {
                    if (text[i] == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                        i++; break;
                    }
                    sb.Append(text[i++]);
                }
                // Rest bis zum Semikolon überspringen
                while (i < text.Length && text[i] != ';') i++;
                e._params.Add(new EntryParam(name, sb.ToString(), true));
            }
            else
            {
                int semi = IndexOfUnbracedSemicolon(text, i);
                e._params.Add(new EntryParam(name, text[i..semi].Trim(), false));
                i = semi;
            }
        }
        return e;
    }

    /// <summary>Semikolon außerhalb von ISPP-Ausdrücken <c>{#...}</c> und einfachen Anführungszeichen.</summary>
    private static int IndexOfUnbracedSemicolon(string t, int start)
    {
        int depth = 0; bool inSingle = false;
        for (int i = start; i < t.Length; i++)
        {
            char c = t[i];
            if (c == '\'' ) inSingle = !inSingle;
            else if (!inSingle && c == '{') depth++;
            else if (!inSingle && c == '}' && depth > 0) depth--;
            else if (c == ';' && depth == 0 && !inSingle) return i;
        }
        return t.Length;
    }

    public static Entry Create(IEnumerable<KeyValuePair<string, string>> values)
    {
        var e = new Entry();
        foreach (var kv in values) e.Set(kv.Key, kv.Value);
        return e;
    }

    public EntryParam? Find(string name) => _params.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public string? Get(string name) => Find(name)?.Value;

    public bool Has(string name) => Find(name) != null;

    /// <summary>Setzt einen Parameter; null oder leer entfernt ihn.</summary>
    public void Set(string name, string? value)
    {
        var p = Find(name);
        if (string.IsNullOrEmpty(value))
        {
            if (p != null) { _params.Remove(p); _original = null; }
            return;
        }
        if (p == null) { _params.Add(new EntryParam(name, value, !UnquotedParams.Contains(name))); _original = null; }
        else if (p.Value != value) { p.Value = value; _original = null; }
    }

    /// <summary>Setzt einen Parameter auch mit leerem Wert (z. B. <c>ValueName: ""</c>).</summary>
    public void SetExplicit(string name, string value, bool quoted = true)
    {
        var p = Find(name);
        if (p == null) _params.Add(new EntryParam(name, value, quoted));
        else { p.Value = value; p.Quoted = quoted || p.Quoted; }
        _original = null;
    }

    public IReadOnlyList<string> GetList(string name) =>
        (Get(name) ?? "").Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

    public void SetList(string name, IEnumerable<string> items) => Set(name, string.Join(' ', items));

    public Entry Clone() => Parse(ToText());

    public string ToText()
    {
        if (_original != null) return _original;
        var sb = new StringBuilder(_indent);
        for (int i = 0; i < _params.Count; i++)
        {
            var p = _params[i];
            if (i > 0) sb.Append("; ");
            if (p.Name.Length > 0) sb.Append(p.Name).Append(": ");
            sb.Append(FormatValue(p));
        }
        return sb.ToString();
    }

    private static string FormatValue(EntryParam p)
    {
        bool mustQuote = p.Value.Contains(';') || p.Value.Contains('"') || p.Value.Length == 0
                         || p.Value != p.Value.Trim();
        // ISPP-Ausdrücke mit Semikolon dürfen unquotiert bleiben
        if (!p.Quoted && p.Value.Contains(';') && p.Value.Contains("{#") && !p.Value.Contains('"')) mustQuote = false;
        bool quote = p.Quoted || mustQuote;
        return quote ? "\"" + p.Value.Replace("\"", "\"\"") + "\"" : p.Value;
    }

    public override string ToString() => ToText();
}

/// <summary>Eine Zeile der Form <c>Schlüssel=Wert</c>.</summary>
public readonly record struct DirectiveLine(string Key, string Value)
{
    public static bool TryParse(string text, out DirectiveLine result)
    {
        int eq = text.IndexOf('=');
        if (eq <= 0) { result = default; return false; }
        var key = text[..eq].Trim();
        if (key.Length == 0 || key.StartsWith(';')) { result = default; return false; }
        var value = text[(eq + 1)..].Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
        result = new DirectiveLine(key, value);
        return true;
    }

    /// <summary>Sprachpräfix (z. B. "de" bei "de.LanguageName") und Name ohne Präfix.</summary>
    public (string? Language, string Name) SplitKey()
    {
        int dot = Key.IndexOf('.');
        return dot > 0 ? (Key[..dot], Key[(dot + 1)..]) : (null, Key);
    }

    public static string Format(string key, string value)
    {
        bool quote = value.Length > 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]));
        return key + "=" + (quote ? "\"" + value + "\"" : value);
    }
}
