using System.Globalization;
using System.Text.Json;

namespace ScriptWorkbench.Core.Localization;

/// <summary>
/// Übersetzungen der Oberfläche. Schlüssel ist der deutsche Text (eingebaute Sprache);
/// fehlt eine Übersetzung, bleibt der deutsche Text stehen.
/// Sprachdateien: &lt;Code&gt;.json im Ordner „Languages“ neben dem Programm oder in %APPDATA%\ScriptWorkbench\Languages,
/// Inhalt { "_name": "English", "Deutscher Text": "Übersetzung", … }.
/// </summary>
public static class Loc
{
    public const string BuiltIn = "de";
    private static Dictionary<string, string> _map = new();
    private static Dictionary<string, string> _mapPlain = new();
    private static HashSet<string> _values = new();

    public static string Current { get; private set; } = BuiltIn;
    /// <summary>Texte, für die in der aktuellen Sprache keine Übersetzung gefunden wurde (für den Selbsttest).</summary>
    public static readonly HashSet<string> Missing = new();
    public static event Action? Changed;

    public static IEnumerable<string> Folders =>
    [
        Path.Combine(AppContext.BaseDirectory, "Languages"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScriptWorkbench", "Languages"),
    ];

    /// <summary>Verfügbare Sprachen: Code und Anzeigename.</summary>
    public static List<(string Code, string Name)> Available()
    {
        var list = new List<(string, string)> { (BuiltIn, "Deutsch") };
        foreach (var dir in Folders.Where(Directory.Exists))
            foreach (var f in Directory.GetFiles(dir, "*.json"))
            {
                var code = Path.GetFileNameWithoutExtension(f);
                if (list.Any(l => l.Item1.Equals(code, StringComparison.OrdinalIgnoreCase))) continue;
                string name = code;
                try { if (Read(f).TryGetValue("_name", out var n)) name = n; } catch { continue; }
                list.Add((code, name));
            }
        return list;
    }

    /// <summary>Sprache aus den Einstellungen; leer = Systemsprache (Deutsch, sonst Englisch, falls vorhanden).</summary>
    public static string Resolve(string? setting)
    {
        if (!string.IsNullOrWhiteSpace(setting)) return setting;
        var sys = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Available().Any(a => a.Code.Equals(sys, StringComparison.OrdinalIgnoreCase)) ? sys
            : Available().Any(a => a.Code == "en") ? "en" : BuiltIn;
    }

    public static void Set(string code, bool notify = true)
    {
        var map = new Dictionary<string, string>();
        if (!code.Equals(BuiltIn, StringComparison.OrdinalIgnoreCase))
        {
            // Programmordner zuerst, Benutzerordner ergänzt/überschreibt
            foreach (var dir in Folders)
            {
                var f = Path.Combine(dir, code + ".json");
                if (!File.Exists(f)) continue;
                try { foreach (var (k, v) in Read(f)) if (k != "_name" && v.Length > 0) map[k] = v; } catch { }
            }
            if (map.Count == 0) code = BuiltIn;
        }
        _map = map;
        _values = new HashSet<string>(map.Values.SelectMany(v => new[] { v, v.Replace("_", "") }));
        _mapPlain = new Dictionary<string, string>();
        foreach (var (k, v) in map) _mapPlain.TryAdd(k.Replace("_", ""), v.Replace("_", ""));
        Current = code;
        if (notify) Changed?.Invoke();
    }

    private static Dictionary<string, string> Read(string file) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file), new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) ?? new();

    /// <summary>Übersetzt einen deutschen Text (mit oder ohne Zugriffstaste „_“).</summary>
    public static string L(string german)
    {
        if (_map.Count == 0 || string.IsNullOrEmpty(german)) return german;
        if (_map.TryGetValue(german, out var t)) return t;
        if (_mapPlain.TryGetValue(german.Replace("_", ""), out t)) return t;
        // Auslassungspunkte und Doppelpunkt am Ende getrennt nachschlagen
        foreach (var suffix in new[] { " …", "…", ":" })
            if (german.EndsWith(suffix) && german.Length > suffix.Length && _mapPlain.TryGetValue(german[..^suffix.Length].Replace("_", ""), out t))
                return t + suffix;
        if (!_values.Contains(german) && System.Text.RegularExpressions.Regex.IsMatch(german, "[a-zäöüß]{3}")) lock (Missing) Missing.Add(german);
        return german;
    }

    /// <summary>Übersetzt eine Vorlage mit Platzhaltern {0}, {1} … und setzt die Werte ein.</summary>
    public static string LF(string germanFormat, params object?[] args)
    {
        try { return string.Format(L(germanFormat), args); }
        catch (FormatException) { return string.Format(germanFormat, args); }
    }
}
