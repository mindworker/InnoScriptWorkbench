using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using ScriptWorkbench.Core.Compiler;
using ScriptWorkbench.Core.Debugging;
using ScriptWorkbench.Core.Validation;
using ScriptWorkbench.Dialogs;
using ScriptWorkbench.Documents;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench;

public partial class MainWindow
{
    private bool _compiling;
    private IsccCompiler? _iscc;
    private DllCompiler? _dll;
    private CancellationTokenSource? _compileCts;

    private DebugSession? _debug;
    private ScriptDocument? _debugDoc;
    private DebugInfo? _debugInfo;
    private string? _debugExe;
    private int _debugTextVersion = -1;
    private List<string> _debugIncludes = new();
    private DebugTarget _target = DebugTarget.Setup;
    private readonly DispatcherTimer _debugTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly List<(ScriptDocument Doc, int Line)> _pausedAt = new();

    private void LogC(CompilerMessage m) => Dispatcher.BeginInvoke(() => Log(_compilerOut, m.Level, m.Text, m.File, m.Line));

    /// <summary>Stellt sicher, dass das Skript gespeichert ist (Rückfrage oder automatisch).</summary>
    private bool EnsureSaved(ScriptDocument d)
    {
        if (d.FilePath != null && !d.IsDirty) return true;
        if (S.AutoSaveBeforeCompile && d.FilePath != null) return Save(d);
        var msg = d.FilePath == null
            ? L("Das Skript muss vor dem Kompilieren gespeichert werden. Jetzt speichern?")
            : L("Das Skript wurde geändert. Vor dem Kompilieren speichern?");
        return Ui.Ask(msg) && Save(d);
    }

    private bool PreCheck(ScriptDocument d)
    {
        if (_compiling) { Ui.Info(L("Eine Kompilierung läuft bereits.")); return false; }
        var inst = AppState.Installation;
        if (inst == null || !File.Exists(inst.IsccPath))
        {
            Ui.Warn(L("Inno Setup (ISCC.exe) wurde nicht gefunden. Bitte unter Werkzeuge ▸ Optionen ▸ Compiler das Verzeichnis angeben."));
            return false;
        }
        if (!EnsureSaved(d)) return false;
        if (S.VerifyCompiledScript)
        {
            var errors = ScriptValidator.Validate(d.Model).Where(x => x.Severity == DiagnosticSeverity.Error).ToList();
            if (errors.Count > 0 && !Ui.Ask(LF("Die Syntaxprüfung meldet {0} Fehler, z. B.:\n\n{1} (Zeile {2})\n\nTrotzdem kompilieren?", errors.Count, errors[0].Message, errors[0].Line + 1)))
            {
                d.ShowLine(errors[0].Line);
                return false;
            }
        }
        return true;
    }

    private void BeginCompileUi(ScriptDocument d)
    {
        _compiling = true;
        _compileCts = new CancellationTokenSource();
        _compilerOut.Clear();
        ShowPane(PaneCompilerOut);
        d.Editor.SetErrorLine(-1);
        var start = $"Kompilierung gestartet [{d.DisplayName} um {DateTime.Now:HH:mm:ss}]";
        Log(_compilerOut, MessageLevel.Info, start);
        SetInfo(start);
        StProgress.Visibility = Visibility.Visible;
        StProgress.IsIndeterminate = true;
        CommandManager.InvalidateRequerySuggested();
    }

    private void EndCompileUi()
    {
        _compiling = false;
        StProgress.Visibility = Visibility.Collapsed;
        StProgress.IsIndeterminate = false;
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    public async Task<bool> CompileActiveAsync()
    {
        var d = _active;
        if (d == null || !PreCheck(d)) return false;
        BeginCompileUi(d);
        try
        {
            var dir = d.Directory!;
            var model = d.Model;
            if (!await PrePostCompile.RunAsync(PrePostCompile.ReadSteps(model, "PreCompile"), dir, "[PreCompile]", LogC, _compileCts!.Token))
            {
                Log(_compilerOut, MessageLevel.Error, L("Abbruch: ein Schritt in [PreCompile] ist fehlgeschlagen."));
                SetInfo(L("Compiler-Fehler!"));
                return false;
            }
            _iscc = new IsccCompiler(AppState.Installation!);
            _iscc.Message += LogC;
            var r = await _iscc.CompileAsync(new CompileOptions { ScriptPath = d.FilePath!, SignTools = S.SignTools, LowPriority = S.LowPriorityCompile }, _compileCts.Token);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); // Ausgabe abarbeiten
            if (r.Aborted) { Log(_compilerOut, MessageLevel.Warning, "Kompilierung abgebrochen."); SetInfo(L("Kompilierung abgebrochen.")); return false; }
            if (!r.Success)
            {
                ReportCompileError(d, r);
                return false;
            }
            if (!await PrePostCompile.RunAsync(PrePostCompile.ReadSteps(model, "PostCompile"), dir, "[PostCompile]", LogC, _compileCts.Token))
                Log(_compilerOut, MessageLevel.Error, L("Ein Schritt in [PostCompile] ist fehlgeschlagen."));
            var done = $"Kompilierung abgeschlossen [{d.DisplayName} um {DateTime.Now:HH:mm:ss}, {r.Elapsed.TotalSeconds:0.0} s]";
            Log(_compilerOut, MessageLevel.Success, done + (r.OutputExe != null ? " – " + r.OutputExe : ""));
            SetInfo(done);
            return true;
        }
        catch (OperationCanceledException) { Log(_compilerOut, MessageLevel.Warning, "Kompilierung abgebrochen."); return false; }
        catch (Exception ex) { Log(_compilerOut, MessageLevel.Error, "Kompilieren fehlgeschlagen: " + ex.Message); return false; }
        finally { _iscc = null; EndCompileUi(); }
    }

    private void ReportCompileError(ScriptDocument d, CompileResult r)
    {
        SetInfo(L("Compiler-Fehler!"));
        Log(_compilerOut, MessageLevel.Error, L("Compiler-Fehler!") + (r.ErrorLine > 0 ? $" Zeile {r.ErrorLine}" : "") + (r.ErrorMessage != null ? ": " + r.ErrorMessage : ""), r.ErrorFile, r.ErrorLine);
        if (r.ErrorLine <= 0) return;
        ScriptDocument? target = d;
        if (r.ErrorFile != null && !r.ErrorFile.Equals(d.FilePath, StringComparison.OrdinalIgnoreCase) && File.Exists(r.ErrorFile))
        {
            OpenFiles([r.ErrorFile]);
            target = Documents.FirstOrDefault(x => r.ErrorFile.Equals(x.FilePath, StringComparison.OrdinalIgnoreCase));
        }
        if (target == null) return;
        Activate(target);
        target.ShowView("Script");
        target.Editor.SetErrorLine(r.ErrorLine - 1);
    }

    private void AbortCompile()
    {
        if (!_compiling) return;
        if (!Ui.Ask(L("Kompilierung abbrechen?"))) return;
        _compileCts?.Cancel();
        _iscc?.Abort();
        _dll?.Abort();
    }

    // ================= Debugger =================

    private void SetTarget(DebugTarget t)
    {
        if (_debug?.IsRunning == true) { Ui.Info(L("Das Ziel lässt sich während eines Debug-Laufs nicht ändern.")); return; }
        _target = t;
        if (_targetButton?.Content is System.Windows.Controls.StackPanel sp)
            foreach (var tb in sp.Children.OfType<System.Windows.Controls.TextBlock>())
                if (tb.Text.Contains(" – [")) tb.Text = TargetText();
    }

    private void DebugParameters()
    {
        var f = new FormDialog(L("Debug-Parameter"), L("Zusätzliche Kommandozeilenparameter für Setup bzw. die Deinstallation, z. B. /LOG oder /LANG=german."));
        var p = f.AddText(L("Parameter"), S.DebugParameters);
        var admin = f.AddCheck(L("Als Administrator ausführen"), S.RunAsAdminWhenDebugging);
        if (!f.ShowDialog()) return;
        S.DebugParameters = p.Value;
        S.RunAsAdminWhenDebugging = admin.Checked;
    }

    private async Task DebugRunAsync(StepMode mode)
    {
        // Laufende, angehaltene Sitzung fortsetzen
        if (_debug is { IsRunning: true })
        {
            if (!_debug.IsPaused) return;
            if (mode == StepMode.RunToCursor && !SetRunToCursor()) return;
            ClearPausedMarks();
            _debug.Continue(mode);
            return;
        }
        var d = _active;
        if (d == null) return;
        if (_target == DebugTarget.Uninstall && DebugSession.UninstExe == null)
        {
            Ui.Info(L("Die Deinstallation lässt sich erst debuggen, nachdem Setup im Debugger erfolgreich installiert hat."));
            return;
        }
        // Für das Debuggen über die Compiler-DLL kompilieren (liefert Debug-Informationen)
        bool needCompile = _debugInfo == null || _debugDoc != d || _debugTextVersion != d.Text.GetHashCode() || d.IsDirty || _debugExe == null || !File.Exists(_debugExe);
        if (needCompile && _target == DebugTarget.Setup)
        {
            if (!PreCheck(d)) return;
            if (!await CompileForDebugAsync(d)) return;
        }
        if (_debugInfo == null) { Ui.Info(L("Zuerst muss das Skript für den Debugger kompiliert werden.")); return; }
        if (mode == StepMode.RunToCursor && !SetRunToCursorPending(d)) return;
        StartDebugSession(d, mode);
    }

    private (int FileIndex, int Line)? _pendingRunToCursor;

    private bool SetRunToCursorPending(ScriptDocument d)
    {
        var fi = FileIndexOf(d);
        int line = d.Editor.TextArea.Caret.Line - 1;
        if (fi == null || _debugInfo?.HasCode(fi.Value, line) != true)
        {
            Ui.Info(L("Auf der Zeile mit dem Cursor wurde kein Code erzeugt. Bitte eine Zeile mit grünem Punkt am Rand wählen."));
            return false;
        }
        _pendingRunToCursor = (fi.Value, line);
        return true;
    }

    private bool SetRunToCursor()
    {
        var d = _active;
        if (d == null || _debug == null) return false;
        var fi = FileIndexOf(d);
        if (fi == null || !_debug.SetRunToCursor(fi.Value, d.Editor.TextArea.Caret.Line - 1))
        {
            Ui.Info(L("Auf der Zeile mit dem Cursor wurde kein Code erzeugt."));
            return false;
        }
        return true;
    }

    private async Task<bool> CompileForDebugAsync(ScriptDocument d)
    {
        BeginCompileUi(d);
        try
        {
            _dll ??= new DllCompiler(AppState.Installation!);
            var dll = _dll;
            void OnMsg(CompilerMessage m) => LogC(m);
            void OnProgress(long cur, long max) => Dispatcher.BeginInvoke(() =>
            {
                if (max <= 0) return;
                StProgress.IsIndeterminate = false; StProgress.Maximum = max; StProgress.Value = cur;
            });
            dll.Message += OnMsg;
            dll.Progress += OnProgress;
            var text = d.Text;
            var opts = new CompileOptions { ScriptPath = d.FilePath!, ScriptText = text, SignTools = S.SignTools };
            var dir = d.Directory!;
            var model = d.Model;
            if (!await PrePostCompile.RunAsync(PrePostCompile.ReadSteps(model, "PreCompile"), dir, "[PreCompile]", LogC, _compileCts!.Token))
            {
                SetInfo(L("Compiler-Fehler!"));
                return false;
            }
            CompileResult r;
            try { r = await Task.Run(() => dll.Compile(opts)); }
            finally { dll.Message -= OnMsg; dll.Progress -= OnProgress; }
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
            if (r.Aborted) { Log(_compilerOut, MessageLevel.Warning, "Kompilierung abgebrochen."); return false; }
            if (!r.Success) { ReportCompileError(d, r); return false; }
            if (r.DebugInfo == null) { Log(_compilerOut, MessageLevel.Error, L("Der Compiler hat keine Debug-Informationen geliefert.")); return false; }
            _debugInfo = DebugInfo.Parse(r.DebugInfo);
            _debugExe = r.OutputExe;
            _debugDoc = d;
            _debugTextVersion = text.GetHashCode();
            _debugIncludes = r.IncludedFiles.ToList();
            _debugBinVersion = r.CompilerBinVersion;
            await PrePostCompile.RunAsync(PrePostCompile.ReadSteps(model, "PostCompile"), dir, "[PostCompile]", LogC, _compileCts.Token);
            var done = $"Kompilierung abgeschlossen [{d.DisplayName} um {DateTime.Now:HH:mm:ss}, {r.Elapsed.TotalSeconds:0.0} s]";
            Log(_compilerOut, MessageLevel.Success, done);
            SetInfo(done);
            d.Editor.HasCodeAt = line => _debugInfo?.HasCode(-1, line) == true;
            d.Editor.TextArea.TextView.Redraw();
            return true;
        }
        catch (Exception ex)
        {
            Log(_compilerOut, MessageLevel.Error, L("Kompilieren für den Debugger fehlgeschlagen: ") + ex.Message);
            return false;
        }
        finally { EndCompileUi(); }
    }

    private uint _debugBinVersion;

    /// <summary>Dateiindex im Sinne der Debug-Informationen: -1 = Hauptskript, sonst Index der Include-Datei.</summary>
    private int? FileIndexOf(ScriptDocument d)
    {
        if (d == _debugDoc) return -1;
        if (d.FilePath == null) return null;
        int i = _debugIncludes.FindIndex(p => p.Equals(d.FilePath, StringComparison.OrdinalIgnoreCase));
        return i >= 0 ? i : null;
    }

    private ScriptDocument? DocOfFileIndex(int fileIndex, bool open)
    {
        if (fileIndex < 0) return _debugDoc;
        if (fileIndex >= _debugIncludes.Count) return null;
        var path = _debugIncludes[fileIndex];
        var d = Documents.FirstOrDefault(x => path.Equals(x.FilePath, StringComparison.OrdinalIgnoreCase));
        if (d == null && open && File.Exists(path)) { OpenFiles([path]); d = Documents.FirstOrDefault(x => path.Equals(x.FilePath, StringComparison.OrdinalIgnoreCase)); }
        return d;
    }

    private void StartDebugSession(ScriptDocument d, StepMode mode)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        _debug = new DebugSession(hwnd, _debugInfo!, _debugBinVersion)
        {
            IsBreakpoint = (fi, line) => DocOfFileIndex(fi, false)?.Editor.Breakpoints.Contains(line) == true,
        };
        if (_pendingRunToCursor is { } rc) { _debug.SetRunToCursor(rc.FileIndex, rc.Line); _pendingRunToCursor = null; }
        _debug.Paused += (fi, line) =>
        {
            var doc = DocOfFileIndex(fi, true);
            if (doc == null) return;
            Activate(doc);
            doc.ShowView("Script");
            doc.Editor.SetDebugLine(line);
            _pausedAt.Add((doc, line));
            BringToFront();
            SetInfo(LF("Angehalten in Zeile {0}", line + 1));
            CommandManager.InvalidateRequerySuggested();
        };
        _debug.Resumed += () => { ClearPausedMarks(); SetInfo(L("Läuft …")); CommandManager.InvalidateRequerySuggested(); };
        _debug.Log += s => Log(_debugOut, MessageLevel.Debug, s);
        _debug.CallStack += s => { foreach (var l in s.Split('\n', StringSplitOptions.RemoveEmptyEntries)) Log(_debugOut, MessageLevel.Info, "  " + l.TrimEnd('\r')); };
        _debug.RuntimeError += (text, fi, line) =>
        {
            var doc = DocOfFileIndex(fi, true);
            if (doc != null && line >= 0) { Activate(doc); doc.ShowView("Script"); doc.Editor.SetDebugLine(line); _pausedAt.Add((doc, line)); }
            BringToFront();
            Log(_debugOut, MessageLevel.Error, L("Laufzeitfehler") + (line >= 0 ? LF(" in Zeile {0}", line + 1) : "") + ": " + text);
            if (S.PauseOnExceptions)
                Ui.Error(L("Laufzeitfehler") + (line >= 0 ? LF(" in Zeile {0}", line + 1) : "") + $":\n\n{text}", L("Laufzeitfehler"));
            CommandManager.InvalidateRequerySuggested();
        };
        _debug.Ended += text =>
        {
            ClearPausedMarks();
            if (!string.IsNullOrEmpty(text)) Log(_debugOut, MessageLevel.Info, "*** " + text);
            Log(_debugOut, MessageLevel.Info, "*** Debug-Lauf beendet");
            SetInfo(L("Debug-Lauf beendet"));
            _debugTimer.Stop();
            CommandManager.InvalidateRequerySuggested();
        };
        _debugOut.Clear();
        ShowPane(PaneDebugOut);
        string exe = _target == DebugTarget.Setup ? _debugExe! : DebugSession.UninstExe!;
        if (_target == DebugTarget.Setup) DebugSession.ResetUninstExe();
        try { _debug.Start(exe, S.DebugParameters, mode, S.RunAsAdminWhenDebugging); }
        catch (Exception ex)
        {
            Log(_debugOut, MessageLevel.Error, "Start fehlgeschlagen: " + ex.Message);
            Ui.Error(L("Setup konnte nicht gestartet werden:\n") + ex.Message);
            return;
        }
        d.Editor.HoverText = off => HoverEvaluate(d, off);
        _debugTimer.Tick -= DebugTick;
        _debugTimer.Tick += DebugTick;
        _debugTimer.Start();
        SetInfo(L("Läuft …"));
        CommandManager.InvalidateRequerySuggested();
    }

    private void DebugTick(object? s, EventArgs e) => _debug?.CheckTerminated();

    private void ClearPausedMarks()
    {
        foreach (var (doc, _) in _pausedAt) doc.Editor.SetDebugLine(-1);
        _pausedAt.Clear();
    }

    private string? HoverEvaluate(ScriptDocument d, int offset)
    {
        if (_debug is not { IsConnected: true, IsPaused: true }) return null;
        var doc = d.Editor.Document;
        var line = doc.GetLineByOffset(offset);
        var text = doc.GetText(line);
        int col = offset - line.Offset;
        var sec = d.Editor.Cache.SectionOf(line.LineNumber);
        if (Editor.LineStateCache.IsCode(sec))
        {
            // Variablen: Anfang des Bezeichners suchen
            int s = col;
            while (s > 0 && (char.IsLetterOrDigit(text[s - 1]) || text[s - 1] == '_')) s--;
            var fi = FileIndexOf(d);
            if (fi == null) return null;
            var (ok, val) = _debug.EvaluateVariable(fi.Value, line.LineNumber - 1, s);
            return ok ? val : null;
        }
        int open = text.LastIndexOf('{', Math.Min(col, text.Length - 1));
        if (open < 0) return null;
        int close = text.IndexOf('}', open);
        if (close < col) return null;
        var c = text.Substring(open, close - open + 1);
        var (ok2, v) = _debug.EvaluateConstant(c);
        return ok2 ? $"{c} = {v}" : null;
    }

    private void EvaluateConstant()
    {
        if (_debug is not { IsConnected: true }) return;
        var f = new FormDialog(L("Konstante auswerten"), L("Konstante mit geschweiften Klammern, z. B. {app} oder {reg:HKLM\\Software\\Firma,Wert|Standard}. Setup muss angehalten sein."));
        var c = f.AddText(L("Konstante"), "{app}", required: true);
        var result = f.AddReadOnly("Ergebnis", "", multiline: true);
        f.Validate = () =>
        {
            var (ok, text) = _debug.EvaluateConstant(c.Value);
            result.Value = ok ? text : L("Fehler: ") + text;
            Log(_debugOut, ok ? MessageLevel.Info : MessageLevel.Warning, $"{c.Value} = {(ok ? text : L("Fehler: ") + text)}");
            return "\u0000"; // Dialog offen lassen
        };
        f.ShowDialogKeepOpen();
    }
}
