namespace ScriptWorkbench.Core.Compiler;

public enum MessageLevel { Info, Warning, Error, Debug, Success }

public sealed record CompilerMessage(DateTime Time, MessageLevel Level, string Text, string? File = null, int Line = 0);

public sealed record SignToolDef(string Name, string Command);

public sealed class CompileOptions
{
    public required string ScriptPath { get; init; }
    /// <summary>Skripttext (für den DLL-Weg; ISCC liest die Datei selbst).</summary>
    public string? ScriptText { get; init; }
    public IReadOnlyList<SignToolDef> SignTools { get; init; } = [];
    public bool LowPriority { get; init; } = true;
    public bool OutputDisabled { get; init; }
}

public sealed class CompileResult
{
    public bool Success { get; set; }
    public bool Aborted { get; set; }
    public string? OutputExe { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ErrorFile { get; set; }
    public int ErrorLine { get; set; }
    public TimeSpan Elapsed { get; set; }
    public byte[]? DebugInfo { get; set; }
    public List<string> IncludedFiles { get; } = new();
    public uint CompilerBinVersion { get; set; }
}
