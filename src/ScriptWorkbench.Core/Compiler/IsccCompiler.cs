using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ScriptWorkbench.Core.Compiler;

/// <summary>Kompiliert über ISCC.exe als eigenen Prozess (Fehler und Warnungen als JSONL).</summary>
public sealed partial class IsccCompiler
{
    private readonly InnoSetupInstallation _inst;
    private Process? _proc;

    public IsccCompiler(InnoSetupInstallation inst) { _inst = inst; }

    public event Action<CompilerMessage>? Message;

    public bool IsRunning => _proc is { HasExited: false };

    public void Abort()
    {
        try { _proc?.Kill(true); } catch { }
    }

    public static string BuildArguments(CompileOptions o)
    {
        var sb = new StringBuilder("-mj");
        foreach (var t in o.SignTools)
            sb.Append(" \"-s").Append(t.Name).Append('=').Append(t.Command.Replace("\"", "$q")).Append('"');
        if (o.OutputDisabled) sb.Append(" -o-");
        sb.Append(" \"").Append(o.ScriptPath).Append('"');
        return sb.ToString();
    }

    public async Task<CompileResult> CompileAsync(CompileOptions o, CancellationToken ct = default)
    {
        var result = new CompileResult();
        var sw = Stopwatch.StartNew();
        var psi = new ProcessStartInfo(_inst.IsccPath, BuildArguments(o))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(o.ScriptPath) ?? Environment.CurrentDirectory,
        };
        _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var successExe = new StringBuilder();
        bool expectExe = false;
        _proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            var line = e.Data;
            if (expectExe && line.Trim().Length > 0) { successExe.Append(line.Trim()); expectExe = false; }
            if (line.StartsWith("Successful compile", StringComparison.OrdinalIgnoreCase)) expectExe = true;
            if (line.Trim().Length == 0) return;
            Message?.Invoke(new CompilerMessage(DateTime.Now, MessageLevel.Info, line.TrimEnd()));
        };
        _proc.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            var msg = ParseJsonLine(e.Data);
            if (msg.Level == MessageLevel.Error && msg.Line > 0 && result.ErrorLine == 0)
            {
                result.ErrorLine = msg.Line; result.ErrorFile = msg.File; result.ErrorMessage = msg.Text;
            }
            else if (msg.Level == MessageLevel.Error && result.ErrorMessage == null) result.ErrorMessage = msg.Text;
            Message?.Invoke(msg);
        };
        _proc.Start();
        try { if (o.LowPriority) _proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        _proc.BeginOutputReadLine();
        _proc.BeginErrorReadLine();
        using (ct.Register(Abort))
            await _proc.WaitForExitAsync(CancellationToken.None);
        _proc.WaitForExit(); // restliche Ausgabe abholen
        sw.Stop();
        result.Elapsed = sw.Elapsed;
        result.Success = _proc.ExitCode == 0;
        result.Aborted = ct.IsCancellationRequested;
        if (result.Success && successExe.Length > 0) result.OutputExe = successExe.ToString();
        _proc.Dispose(); _proc = null;
        return result;
    }

    /// <summary>Wertet eine JSONL-Zeile von ISCC aus; andere Zeilen werden als Text durchgereicht.</summary>
    public static CompilerMessage ParseJsonLine(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var r = doc.RootElement;
            string text = r.TryGetProperty("message", out var m) ? m.GetString() ?? "" : line;
            string sev = r.TryGetProperty("severity", out var s) ? s.GetString() ?? "" : "";
            int ln = r.TryGetProperty("line", out var l) && l.TryGetInt32(out var li) ? li : 0;
            string? file = r.TryGetProperty("filename", out var f) ? f.GetString() : null;
            var level = sev.Equals("error", StringComparison.OrdinalIgnoreCase) ? MessageLevel.Error
                : sev.Equals("warning", StringComparison.OrdinalIgnoreCase) ? MessageLevel.Warning : MessageLevel.Info;
            // Warnungen enthalten die Zeile im Text: "   Line 11: Warning: ..."
            if (ln == 0 && LineInText().Match(text) is { Success: true } mm) ln = int.Parse(mm.Groups[1].Value);
            return new CompilerMessage(DateTime.Now, level, text.Trim(), file, ln);
        }
        catch (JsonException)
        {
            return new CompilerMessage(DateTime.Now, MessageLevel.Error, line.Trim());
        }
    }

    [GeneratedRegex(@"^\s*Line (\d+):")]
    private static partial Regex LineInText();
}
