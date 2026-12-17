using System.Text;
using ScriptWorkbench.Core.IO;
using ScriptWorkbench.Core.Model;

namespace ScriptWorkbench.Core.Generators;

/// <summary>Importe aus INI-, Meldungs- und Registry-Dateien sowie Exporte einzelner Abschnitte.</summary>
public static class Importers
{
    /// <summary>INI-Datei → [INI]-Einträge.</summary>
    public static List<string> FromIni(string text, string targetFile)
    {
        var lines = new List<string>();
        string? section = null;
        foreach (var (_, raw, _) in ScriptModel.SplitLines(text))
        {
            var l = raw.Trim();
            if (l.Length == 0 || l.StartsWith(';') || l.StartsWith('#')) continue;
            if (l.StartsWith('[') && l.EndsWith(']')) { section = l[1..^1]; continue; }
            if (section == null) continue;
            int eq = l.IndexOf('=');
            if (eq < 0) continue;
            var e = new Entry();
            e.Set("Filename", targetFile);
            e.Set("Section", section);
            e.Set("Key", l[..eq].Trim());
            e.Set("String", l[(eq + 1)..].Trim());
            lines.Add(e.ToText());
        }
        return lines;
    }

    /// <summary>Meldungsdatei (.isl) → Zeilen für [Messages]; optional mit Sprachpräfix.</summary>
    public static List<string> FromMessagesFile(string text, string? languagePrefix = null)
    {
        var lines = new List<string>();
        bool inMessages = false;
        foreach (var (_, raw, _) in ScriptModel.SplitLines(text))
        {
            var l = raw.Trim();
            if (l.StartsWith('[') && l.EndsWith(']')) { inMessages = l.Equals("[Messages]", StringComparison.OrdinalIgnoreCase); continue; }
            if (!inMessages || l.Length == 0 || l.StartsWith(';')) continue;
            if (!DirectiveLine.TryParse(l, out var d)) continue;
            lines.Add((languagePrefix != null ? languagePrefix + "." : "") + d.Key + "=" + d.Value);
        }
        return lines;
    }

    /// <summary>Registry-Export (.reg, Version 5 oder REGEDIT4) → [Registry]-Einträge.</summary>
    public static List<string> FromRegFile(string text)
    {
        var result = new List<string>();
        // Fortsetzungszeilen (Zeilenende "\") zusammenfügen
        var logical = new List<string>();
        var cur = new StringBuilder();
        foreach (var (_, raw, _) in ScriptModel.SplitLines(text))
        {
            var l = raw.TrimEnd();
            if (l.EndsWith('\\') && !l.TrimStart().StartsWith('[')) { cur.Append(l[..^1].Trim()); continue; }
            cur.Append(cur.Length > 0 ? l.Trim() : l);
            logical.Add(cur.ToString()); cur.Clear();
        }
        string? root = null, subkey = null;
        foreach (var raw in logical)
        {
            var l = raw.Trim();
            if (l.Length == 0 || l.StartsWith(';') || l.StartsWith("Windows Registry Editor", StringComparison.OrdinalIgnoreCase) || l == "REGEDIT4") continue;
            if (l.StartsWith('['))
            {
                bool delete = l.StartsWith("[-");
                var path = l.Trim('[', ']').TrimStart('-');
                int bs = path.IndexOf('\\');
                root = MapRoot(bs < 0 ? path : path[..bs]);
                subkey = bs < 0 ? "" : path[(bs + 1)..];
                if (root == null) continue;
                var e = new Entry();
                e.Set("Root", root); e.Set("Subkey", subkey);
                if (delete) e.Set("Flags", "deletekey");
                else e.Set("Flags", "uninsdeletekeyifempty");
                result.Add(e.ToText());
                continue;
            }
            if (root == null || subkey == null) continue;
            int eq = FindValueSeparator(l);
            if (eq < 0) continue;
            var name = l[..eq].Trim();
            name = name == "@" ? "" : Unquote(name);
            var data = l[(eq + 1)..].Trim();
            var en = new Entry();
            en.Set("Root", root); en.Set("Subkey", subkey);
            if (data == "-")
            {
                en.Set("ValueType", "none");
                en.SetExplicit("ValueName", name);
                en.Set("Flags", "deletevalue");
                result.Add(en.ToText());
                continue;
            }
            var (type, value) = ConvertData(data);
            en.Set("ValueType", type);
            en.SetExplicit("ValueName", name);
            en.SetExplicit("ValueData", value);
            en.Set("Flags", "uninsdeletevalue");
            result.Add(en.ToText());
        }
        return result;
    }

    private static int FindValueSeparator(string l)
    {
        if (l.StartsWith('@')) return l.IndexOf('=');
        if (!l.StartsWith('"')) return -1;
        for (int i = 1; i < l.Length; i++)
        {
            if (l[i] == '\\') { i++; continue; }
            if (l[i] == '"') return l.IndexOf('=', i);
        }
        return -1;
    }

    private static string Unquote(string s)
    {
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"') s = s[1..^1];
        return s.Replace("\\\"", "\"").Replace("\\\\", "\\");
    }

    private static (string Type, string Value) ConvertData(string data)
    {
        if (data.StartsWith('"')) return ("string", EscapeBraces(Unquote(data)));
        if (data.StartsWith("dword:", StringComparison.OrdinalIgnoreCase)) return ("dword", "$" + Convert.ToUInt32(data[6..].Trim(), 16).ToString("X"));
        if (data.StartsWith("hex(b):", StringComparison.OrdinalIgnoreCase))
        {
            var b = ParseHex(data[7..]);
            return ("qword", "$" + BitConverter.ToUInt64(b.Concat(new byte[8]).Take(8).ToArray()).ToString("X"));
        }
        if (data.StartsWith("hex(2):", StringComparison.OrdinalIgnoreCase))
            return ("expandsz", EscapeBraces(Utf16(ParseHex(data[7..])).TrimEnd('\0')));
        if (data.StartsWith("hex(7):", StringComparison.OrdinalIgnoreCase))
        {
            var parts = Utf16(ParseHex(data[7..])).TrimEnd('\0').Split('\0');
            return ("multisz", string.Join("{break}", parts.Select(EscapeBraces)));
        }
        if (data.StartsWith("hex:", StringComparison.OrdinalIgnoreCase))
            return ("binary", string.Join(' ', ParseHex(data[4..]).Select(b => b.ToString("x2"))));
        return ("string", data);
    }

    private static string EscapeBraces(string s) => s.Replace("{", "{{");
    private static string Utf16(byte[] b) => Encoding.Unicode.GetString(b);
    private static byte[] ParseHex(string s) =>
        s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => Convert.ToByte(x, 16)).ToArray();

    private static string? MapRoot(string r) => r.ToUpperInvariant() switch
    {
        "HKEY_CURRENT_USER" or "HKCU" => "HKCU",
        "HKEY_LOCAL_MACHINE" or "HKLM" => "HKLM",
        "HKEY_CLASSES_ROOT" or "HKCR" => "HKCR",
        "HKEY_USERS" or "HKU" => "HKU",
        "HKEY_CURRENT_CONFIG" or "HKCC" => "HKCC",
        _ => null,
    };

    // --- Exporte
    public static string ExportIni(ScriptModel m, string? onlyFile = null)
    {
        var sb = new StringBuilder();
        foreach (var grp in m.Entries("INI").Where(e => onlyFile == null || string.Equals(e.Entry.Get("Filename"), onlyFile, StringComparison.OrdinalIgnoreCase))
                     .GroupBy(e => e.Entry.Get("Section") ?? ""))
        {
            sb.Append('[').Append(grp.Key).AppendLine("]");
            foreach (var (_, e) in grp) if (e.Get("Key") is { } k) sb.Append(k).Append('=').AppendLine(e.Get("String") ?? "");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static string ExportMessages(ScriptModel m)
    {
        var sb = new StringBuilder("[Messages]\r\n");
        foreach (var l in m.LinesOfSection("Messages")) if (l.Kind == LineKind.Directive) sb.AppendLine(l.Text.Trim());
        return sb.ToString();
    }

    public static string ExportRegistry(ScriptModel m)
    {
        var sb = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n");
        string? lastKey = null;
        foreach (var (_, e) in m.Entries("Registry"))
        {
            var root = (e.Get("Root") ?? "HKCU").ToUpperInvariant().TrimEnd('2', '3', '4', '6');
            var full = root switch { "HKCU" => "HKEY_CURRENT_USER", "HKLM" or "HKA" => "HKEY_LOCAL_MACHINE", "HKCR" => "HKEY_CLASSES_ROOT", "HKU" => "HKEY_USERS", "HKCC" => "HKEY_CURRENT_CONFIG", _ => root };
            var key = full + "\\" + (e.Get("Subkey") ?? "");
            if (key != lastKey) { if (lastKey != null) sb.AppendLine(); sb.Append('[').Append(key).AppendLine("]"); lastKey = key; }
            var type = (e.Get("ValueType") ?? "none").ToLowerInvariant();
            if (type == "none") continue;
            var name = e.Get("ValueName") ?? "";
            var data = e.Get("ValueData") ?? "";
            var n = name.Length == 0 ? "@" : "\"" + name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            string v = type switch
            {
                "dword" => "dword:" + ParseInt(data).ToString("x8"),
                "qword" => "hex(b):" + string.Join(",", BitConverter.GetBytes((ulong)ParseInt(data)).Select(b => b.ToString("x2"))),
                "binary" => "hex:" + string.Join(",", data.Split(' ', StringSplitOptions.RemoveEmptyEntries)),
                "expandsz" => "hex(2):" + string.Join(",", Encoding.Unicode.GetBytes(data + "\0").Select(b => b.ToString("x2"))),
                "multisz" => "hex(7):" + string.Join(",", Encoding.Unicode.GetBytes(data.Replace("{break}", "\0") + "\0\0").Select(b => b.ToString("x2"))),
                _ => "\"" + data.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"",
            };
            sb.Append(n).Append('=').AppendLine(v);
        }
        return sb.ToString();
    }

    private static long ParseInt(string s)
    {
        s = s.Trim();
        if (s.StartsWith('$')) return Convert.ToInt64(s[1..], 16);
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return Convert.ToInt64(s[2..], 16);
        return long.TryParse(s, out var v) ? v : 0;
    }

    public static string ReadText(string path) => ScriptFile.Load(path).Text;
}
