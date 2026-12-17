using System.Globalization;
using System.Text.Json;

namespace ScriptWorkbench.Core.Localization;

/// <summary>
/// UI translations. The key is the English text (the built-in language);
/// if a translation is missing, the English text is shown.
/// Language files: &lt;code&gt;.json in the "Languages" folder next to the program or in %APPDATA%\ScriptWorkbench\Languages,
/// content { "_name": "Deutsch", "English text": "Translation", … }.
/// </summary>
public static class Loc
{
    public const string BuiltIn = "en";
    private static Dictionary<string, string> _map = new();
    private static Dictionary<string, string> _mapPlain = new();
    private static HashSet<string> _values = new();

    public static string Current { get; private set; } = BuiltIn;
    /// <summary>Texts for which no translation was found in the current language (for the self-test).</summary>
    public static readonly HashSet<string> Missing = new();
    public static event Action? Changed;

    public static IEnumerable<string> Folders =>
    [
        Path.Combine(AppContext.BaseDirectory, "Languages"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScriptWorkbench", "Languages"),
    ];

    /// <summary>Available languages: code and display name.</summary>
    public static List<(string Code, string Name)> Available()
    {
        var list = new List<(string, string)> { (BuiltIn, "English") };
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

    /// <summary>Language from the settings; empty = system language if a file exists for it, otherwise English.</summary>
    public static string Resolve(string? setting)
    {
        if (!string.IsNullOrWhiteSpace(setting)) return setting;
        var sys = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Available().Any(a => a.Code.Equals(sys, StringComparison.OrdinalIgnoreCase)) ? sys
            : BuiltIn;
    }

    public static void Set(string code, bool notify = true)
    {
        var map = new Dictionary<string, string>();
        if (!code.Equals(BuiltIn, StringComparison.OrdinalIgnoreCase))
        {
            // Program folder first, user folder adds/overrides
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

    /// <summary>Translates an English text (with or without the access key "_").</summary>
    public static string L(string text)
    {
        if (_map.Count == 0 || string.IsNullOrEmpty(text)) return text;
        if (_map.TryGetValue(text, out var t)) return t;
        if (_mapPlain.TryGetValue(text.Replace("_", ""), out t)) return t;
        // Look up trailing ellipsis and colon separately
        foreach (var suffix in new[] { " …", "…", ":" })
            if (text.EndsWith(suffix) && text.Length > suffix.Length && _mapPlain.TryGetValue(text[..^suffix.Length].Replace("_", ""), out t))
                return t + suffix;
        if (!_values.Contains(text) && System.Text.RegularExpressions.Regex.IsMatch(text, "[a-zäöüß]{3}")) lock (Missing) Missing.Add(text);
        return text;
    }

    /// <summary>Translates a template with placeholders {0}, {1} … and inserts the values.</summary>
    public static string LF(string format, params object?[] args)
    {
        try { return string.Format(L(format), args); }
        catch (FormatException) { return string.Format(format, args); }
    }
}
