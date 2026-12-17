namespace ScriptWorkbench.Core.IO;

public static class PathUtil
{
    /// <summary>Relativer Pfad zu <paramref name="baseDir"/>, falls auf demselben Laufwerk; Konstanten bleiben unverändert.</summary>
    public static string MakeRelative(string path, string? baseDir)
    {
        if (string.IsNullOrEmpty(baseDir) || path.StartsWith('{') || !Path.IsPathRooted(path)) return path;
        try
        {
            if (!string.Equals(Path.GetPathRoot(path), Path.GetPathRoot(baseDir), StringComparison.OrdinalIgnoreCase)) return path;
            return Path.GetRelativePath(baseDir, path);
        }
        catch { return path; }
    }

    public static string MakeAbsolute(string path, string? baseDir)
    {
        if (string.IsNullOrEmpty(baseDir) || path.StartsWith('{') || Path.IsPathRooted(path) || path.Contains("{#")) return path;
        try { return Path.GetFullPath(Path.Combine(baseDir, path)); } catch { return path; }
    }

    /// <summary>Quellverzeichnis des Skripts (SourceDir relativ zum Skriptordner).</summary>
    public static string? SourceDirectory(string? scriptPath, string? sourceDirDirective)
    {
        var dir = scriptPath == null ? null : Path.GetDirectoryName(Path.GetFullPath(scriptPath));
        if (string.IsNullOrEmpty(sourceDirDirective)) return dir;
        return MakeAbsolute(sourceDirDirective, dir);
    }
}
