using System.Diagnostics;
using System.Text;
using ScriptWorkbench.Core.Localization;
using ScriptWorkbench.Core.Model;

namespace ScriptWorkbench.Core.Compiler;

public sealed record CompileStep(string Name, string Parameters, bool AbortOnError, bool CmdPrompt, bool RedirectOutput);

/// <summary>Führt die Schritte aus [PreCompile] bzw. [PostCompile] aus (Erweiterung der IDE; ISCC ignoriert die Abschnitte).</summary>
public static class PrePostCompile
{
    static PrePostCompile() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static List<CompileStep> ReadSteps(ScriptModel model, string section) =>
        model.Entries(section).Select(e =>
        {
            var flags = e.Entry.GetList("Flags").Select(f => f.ToLowerInvariant()).ToHashSet();
            return new CompileStep(e.Entry.Get("Name") ?? "", e.Entry.Get("Parameters") ?? "",
                flags.Contains("abortonerror"), flags.Contains("cmdprompt"), flags.Contains("redirectoutput"));
        }).Where(s => s.Name.Length > 0).ToList();

    /// <summary>Führt die Schritte nacheinander aus. Gibt false zurück, wenn ein Schritt mit abortonerror fehlschlug.</summary>
    public static async Task<bool> RunAsync(IEnumerable<CompileStep> steps, string scriptDir, string label,
        Action<CompilerMessage> log, CancellationToken ct)
    {
        var list = steps.ToList();
        if (list.Count == 0) return true;
        log(new CompilerMessage(DateTime.Now, MessageLevel.Info, LF("{0}: processing started.", label)));
        foreach (var s in list)
        {
            ct.ThrowIfCancellationRequested();
            var file = Environment.ExpandEnvironmentVariables(s.Name);
            if (!Path.IsPathRooted(file) && File.Exists(Path.Combine(scriptDir, file))) file = Path.Combine(scriptDir, file);
            log(new CompilerMessage(DateTime.Now, MessageLevel.Info, $"{Loc.L("Running: ")}{s.Name} {s.Parameters}".TrimEnd()));
            var psi = s.CmdPrompt
                ? new ProcessStartInfo("cmd.exe", $"/c \"\"{file}\" {s.Parameters}\"")
                : new ProcessStartInfo(file, s.Parameters);
            psi.WorkingDirectory = scriptDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = s.RedirectOutput;
            if (s.RedirectOutput)
            {
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            }
            int exit;
            try
            {
                using var p = Process.Start(psi)!;
                if (s.RedirectOutput)
                {
                    p.OutputDataReceived += (_, e) => { if (e.Data != null) log(new CompilerMessage(DateTime.Now, MessageLevel.Info, "   " + e.Data)); };
                    p.ErrorDataReceived += (_, e) => { if (e.Data != null) log(new CompilerMessage(DateTime.Now, MessageLevel.Warning, "   " + e.Data)); };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                }
                await p.WaitForExitAsync(ct);
                exit = p.ExitCode;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log(new CompilerMessage(DateTime.Now, MessageLevel.Error, LF("Error running \"{0}\": {1}", s.Name, ex.Message)));
                if (s.AbortOnError) return false;
                continue;
            }
            if (exit != 0)
            {
                log(new CompilerMessage(DateTime.Now, s.AbortOnError ? MessageLevel.Error : MessageLevel.Warning, LF("\"{0}\" ended with exit code {1}.", s.Name, exit)));
                if (s.AbortOnError) return false;
            }
        }
        log(new CompilerMessage(DateTime.Now, MessageLevel.Info, LF("{0}: processing finished.", label)));
        return true;
    }
}
