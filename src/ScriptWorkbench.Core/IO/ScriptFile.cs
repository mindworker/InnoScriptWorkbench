using System.Text;

namespace ScriptWorkbench.Core.IO;

public enum SaveEncoding { Auto, Utf8 }

/// <summary>Ergebnis des Ladens: Text plus Angaben, mit denen sich die Datei byte-identisch zurückschreiben lässt.</summary>
public sealed record LoadedScript(string Text, Encoding Encoding, bool HasBom);

public static class ScriptFile
{
    static ScriptFile() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static Encoding Ansi => Encoding.GetEncoding(1252);
    private static readonly UTF8Encoding Utf8Strict = new(false, true);

    public static LoadedScript Load(string path) => Decode(File.ReadAllBytes(path));

    public static LoadedScript Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return new LoadedScript(new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3), new UTF8Encoding(true), true);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return new LoadedScript(Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), Encoding.Unicode, true);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return new LoadedScript(Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2), Encoding.BigEndianUnicode, true);
        try
        {
            var text = Utf8Strict.GetString(bytes);
            return new LoadedScript(text, new UTF8Encoding(false), false);
        }
        catch (DecoderFallbackException)
        {
            return new LoadedScript(Ansi.GetString(bytes), Ansi, false);
        }
    }

    /// <summary>Kodiert den Text für das Speichern.</summary>
    /// <param name="original">Kodierung beim Laden (null bei neuen Dateien).</param>
    public static byte[] Encode(string text, SaveEncoding mode, LoadedScript? original)
    {
        Encoding enc;
        bool bom;
        if (mode == SaveEncoding.Utf8)
        {
            enc = new UTF8Encoding(false);
            bom = original?.HasBom ?? true;
            if (original != null && original.Encoding.CodePage != 65001) bom = true;
        }
        else if (original != null && original.Encoding.CodePage != 65001 && original.Encoding.CodePage != 1252)
        {
            enc = original.Encoding; bom = original.HasBom; // UTF-16 bleibt UTF-16
        }
        else
        {
            // Auto: ANSI, solange der Text darin darstellbar ist, sonst UTF-8 mit BOM
            bool ansiOk = CanEncodeAnsi(text);
            if (original != null && original.Encoding.CodePage == 65001)
            { enc = new UTF8Encoding(false); bom = original.HasBom; }
            else if (ansiOk) { enc = Ansi; bom = false; }
            else { enc = new UTF8Encoding(false); bom = true; }
        }
        var body = enc.GetBytes(text);
        if (!bom) return body;
        var pre = enc.CodePage == 65001 ? new byte[] { 0xEF, 0xBB, 0xBF } : enc.GetPreamble();
        var all = new byte[pre.Length + body.Length];
        pre.CopyTo(all, 0); body.CopyTo(all, pre.Length);
        return all;
    }

    public static bool CanEncodeAnsi(string text)
    {
        var enc = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        try { enc.GetBytes(text); return true; } catch (EncoderFallbackException) { return false; }
    }

    /// <summary>Speichert atomar; optional mit Sicherungskopie (*.~iss).</summary>
    public static void Save(string path, byte[] data, bool backup)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (backup && File.Exists(path))
            File.Copy(path, Path.ChangeExtension(path, ".~" + Path.GetExtension(path).TrimStart('.')), true);
        var tmp = Path.Combine(dir, "." + Path.GetFileName(path) + ".tmp");
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, path, true);
    }
}
