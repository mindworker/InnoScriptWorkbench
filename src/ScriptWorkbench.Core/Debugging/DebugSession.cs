using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ScriptWorkbench.Core.Debugging;

public enum StepMode { Run, StepInto, StepOver, StepOut, RunToCursor }
public enum DebugTarget { Setup, Uninstall }

/// <summary>
/// Debug-Server nach dem Protokoll von Inno Setup: Setup meldet jeden Eintrag per Fensternachricht,
/// die IDE entscheidet über Anhalten (Haltepunkte, Einzelschritt). Die Nachrichten müssen über
/// <see cref="WndProc"/> vom Fenster mit <see cref="ServerWindow"/> hereingereicht werden.
/// </summary>
public sealed class DebugSession
{
    private const int WM_USER = 0x400, WM_COPYDATA = 0x4A;
    private const int WM_Debugger_Hello = WM_USER + 0x700, WM_Debugger_Goodbye = WM_USER + 0x701,
        WM_Debugger_Stepped = WM_USER + 0x702, WM_Debugger_SteppedIntermediate = WM_USER + 0x703,
        WM_Debugger_Exception = WM_USER + 0x704, WM_Debugger_SetForegroundWindow = WM_USER + 0x705,
        WM_Debugger_QueryVersion = WM_USER + 0x706, WM_Debugger_CallStackCount = WM_USER + 0x707;
    private const int CD_Debugger_ReplyW = 0x700, CD_Debugger_ExceptionW = 0x701, CD_Debugger_UninstExeW = 0x702,
        CD_Debugger_LogMessageW = 0x703, CD_Debugger_TempDirW = 0x704, CD_Debugger_CallStackW = 0x705;
    private const int WM_DebugClient_Detach = WM_USER + 0x800, WM_DebugClient_Continue = WM_USER + 0x801;
    private const int CD_DebugClient_EvaluateConstantW = 0x800, CD_DebugClient_EvaluateVariableEntry = 0x801,
        CD_DebugClient_CompiledCodeTextA = 0x802, CD_DebugClient_CompiledCodeDebugInfoA = 0x803;

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

    [DllImport("user32")] private static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32")] private static extern bool SendNotifyMessageW(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32")] private static extern bool ReplyMessage(IntPtr result);
    [DllImport("user32")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32")] private static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32")] private static extern bool BringWindowToTop(IntPtr hWnd);
    private const int ASFW_ANY = -1, SW_RESTORE = 9;

    /// <summary>
    /// Holt ein Fenster von Setup nach vorn. Windows erlaubt das nur dem Vordergrundprozess; deshalb wird
    /// die Eingabe kurz mit dem aktuellen Vordergrundfenster verbunden.
    /// </summary>
    private static void ForceForeground(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return;
        if (IsIconic(hWnd)) ShowWindow(hWnd, SW_RESTORE);
        if (SetForegroundWindow(hWnd)) return;
        var fg = GetForegroundWindow();
        uint fgThread = GetWindowThreadProcessId(fg, out _), me = GetCurrentThreadId();
        bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
        try { BringWindowToTop(hWnd); SetForegroundWindow(hWnd); }
        finally { if (attached) AttachThreadInput(me, fgThread, false); }
    }
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("kernel32")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] private static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32")] private static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32")] private static extern bool GetExitCodeProcess(IntPtr h, out uint code);

    private readonly DebugInfo _info;
    private readonly uint _binVersion;
    private Process? _process;
    private IntPtr _clientWnd, _clientProcess;
    private string? _reply, _exceptionText, _tempDir;
    private DebugEntry _runToCursor;

    public DebugSession(IntPtr serverWindow, DebugInfo info, uint compilerBinVersion)
    {
        ServerWindow = serverWindow; _info = info; _binVersion = compilerBinVersion;
    }

    public IntPtr ServerWindow { get; }
    public DebugInfo Info => _info;
    public bool IsRunning { get; private set; }
    public bool IsPaused { get; private set; }
    public bool IsConnected => _clientWnd != IntPtr.Zero;
    public bool PausedAtCodeLine { get; private set; }
    public StepMode Mode { get; private set; }
    /// <summary>Pfad der unins000.exe, sobald Setup ihn gemeldet hat.</summary>
    public static string? UninstExe { get; private set; }

    /// <summary>Prüft, ob auf (Dateiindex, Zeile 0-basiert) ein Haltepunkt liegt.</summary>
    public Func<int, int, bool> IsBreakpoint { get; set; } = (_, _) => false;

    public event Action<int, int>? Paused;                 // FileIndex, Zeile
    public event Action? Resumed;
    public event Action<int, int>? LineProcessed;          // FileIndex, Zeile (für Markierungen)
    public event Action<string>? Log;
    public event Action<string, int, int>? RuntimeError;   // Text, FileIndex, Zeile
    public event Action<string>? CallStack;
    public event Action<string>? Ended;

    public void Start(string exe, string userParameters, StepMode mode, bool runAsAdmin)
    {
        Mode = mode;
        var psi = new ProcessStartInfo(exe, $"/DEBUGWND=${(uint)ServerWindow.ToInt64():X} {userParameters}".Trim())
        {
            UseShellExecute = true,
            Verb = runAsAdmin ? "runas" : "open",
            WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
        };
        // Setup (und die Rechteabfrage beim Neustart mit Administratorrechten) darf sich nach vorn holen
        AllowSetForegroundWindow(ASFW_ANY);
        _process = Process.Start(psi) ?? throw new InvalidOperationException(L("Prozess konnte nicht gestartet werden"));
        IsRunning = true; IsPaused = false;
        Log?.Invoke(LF("*** {0} gestartet", Path.GetFileName(exe)));
        Log?.Invoke(L("*** Verlangt Setup Administratorrechte, erscheint zuerst die Abfrage der Benutzerkontensteuerung (notfalls in der Taskleiste)."));
    }

    /// <summary>Für "Ausführen bis Cursor": liefert false, wenn auf der Zeile kein Code erzeugt wurde.</summary>
    public bool SetRunToCursor(int fileIndex, int line)
    {
        var e = _info.FirstOnLine(fileIndex, line);
        if (e == null) return false;
        _runToCursor = e.Value;
        return true;
    }

    public void Continue(StepMode mode)
    {
        if (mode == StepMode.StepOut && !PausedAtCodeLine) mode = StepMode.StepInto;
        Mode = mode;
        if (!IsPaused) return;
        IsPaused = false;
        AllowSetForegroundWindow(ASFW_ANY);
        Resumed?.Invoke();
        SendNotifyMessageW(_clientWnd, WM_DebugClient_Continue, mode == StepMode.StepOver ? 1 : 0, IntPtr.Zero);
    }

    /// <summary>Hält beim nächsten Eintrag an; false, wenn bereits eine Pause aussteht.</summary>
    public bool Pause()
    {
        if (!IsRunning || IsPaused) return true;
        if (Mode == StepMode.StepInto) return false;
        Mode = StepMode.StepInto;
        return true;
    }

    public void Detach()
    {
        if (_clientWnd != IntPtr.Zero) SendNotifyMessageW(_clientWnd, WM_DebugClient_Detach, IntPtr.Zero, IntPtr.Zero);
        Stop(L("Debugger getrennt"));
    }

    public void Terminate()
    {
        var h = _clientProcess != IntPtr.Zero ? _clientProcess : _process?.Handle ?? IntPtr.Zero;
        if (h == IntPtr.Zero) return;
        Log?.Invoke(L("*** Prozess wird beendet"));
        TerminateProcess(h, 6);
        if (WaitForSingleObject(h, 5000) != 0x102 && !string.IsNullOrEmpty(_tempDir))
        {
            var dir = _tempDir; _tempDir = null;
            Log?.Invoke(L("*** Entferne übriges temporäres Verzeichnis: ") + dir);
            Thread.Sleep(50);
            try { Directory.Delete(dir, true); } catch { Log?.Invoke(L("*** Temporäres Verzeichnis konnte nicht entfernt werden")); }
        }
        Stop(null);
    }

    /// <summary>Regelmäßig aufrufen: erkennt das Prozessende.</summary>
    public void CheckTerminated()
    {
        if (!IsRunning) return;
        var h = _clientProcess != IntPtr.Zero ? _clientProcess : _process?.Handle ?? IntPtr.Zero;
        if (h != IntPtr.Zero && WaitForSingleObject(h, 0) == 0) Stop(null);
    }

    private void Stop(string? reason)
    {
        if (!IsRunning) return;
        IsRunning = false; IsPaused = false;
        string text = reason ?? "";
        try
        {
            if (reason == null && _process != null && _process.HasExited)
                text = $"{Path.GetFileName(_process.StartInfo.FileName)} Exit-Code: {_process.ExitCode}";
        }
        catch { }
        if (_clientProcess != IntPtr.Zero) { CloseHandle(_clientProcess); _clientProcess = IntPtr.Zero; }
        _clientWnd = IntPtr.Zero;
        Ended?.Invoke(text);
    }

    /// <summary>Wertet eine Konstante wie <c>{app}</c> im laufenden Setup aus.</summary>
    public (bool Ok, string Text) EvaluateConstant(string constant)
    {
        if (_clientWnd == IntPtr.Zero) return (false, L("Setup ist nicht verbunden."));
        var bytes = Encoding.Unicode.GetBytes(constant);
        var r = SendCopyData(_clientWnd, CD_DebugClient_EvaluateConstantW, bytes);
        return r switch
        {
            1 => (true, _reply ?? ""),
            2 => (false, _reply ?? "Fehler"),
            _ => (false, L("Unbekannter Fehler aufgetreten.")),
        };
    }

    public (bool Ok, string Text) EvaluateVariable(int fileIndex, int line0, int col0)
    {
        if (_clientWnd == IntPtr.Zero) return (false, L("Setup ist nicht verbunden."));
        var v = _info.Variables.FirstOrDefault(x => x.FileIndex == fileIndex && x.Line1 == line0 + 1 && x.Col1 == col0 + 1);
        if (v.Raw == null) return (false, L("Keine Variable an dieser Stelle."));
        var r = SendCopyData(_clientWnd, CD_DebugClient_EvaluateVariableEntry, v.Raw);
        return r == 1 ? (true, _reply ?? "") : (false, _reply ?? L("Unbekannter Fehler aufgetreten."));
    }

    private long SendCopyData(IntPtr target, int id, byte[] data)
    {
        _reply = null;
        var mem = Marshal.AllocHGlobal(Math.Max(1, data.Length));
        var cds = Marshal.AllocHGlobal(Marshal.SizeOf<COPYDATASTRUCT>());
        try
        {
            Marshal.Copy(data, 0, mem, data.Length);
            Marshal.StructureToPtr(new COPYDATASTRUCT { dwData = id, cbData = data.Length, lpData = mem }, cds, false);
            return SendMessageW(target, WM_COPYDATA, ServerWindow, cds).ToInt64();
        }
        finally { Marshal.FreeHGlobal(cds); Marshal.FreeHGlobal(mem); }
    }

    /// <summary>Fensterprozedur-Hook. Gibt das Ergebnis zurück und setzt handled.</summary>
    public IntPtr WndProc(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_Debugger_QueryVersion:
                handled = true; return (IntPtr)_binVersion;
            case WM_Debugger_Hello:
            {
                handled = true;
                _clientWnd = wParam;
                if (GetWindowThreadProcessId(_clientWnd, out var clientPid) != 0) AllowSetForegroundWindow((int)clientPid);
                if (_clientProcess != IntPtr.Zero) CloseHandle(_clientProcess);
                if (GetWindowThreadProcessId(_clientWnd, out var pid) != 0)
                    _clientProcess = OpenProcess(0x00100000 | 0x0001 /* SYNCHRONIZE | TERMINATE */, false, pid);
                if (lParam != IntPtr.Zero) SendCopyData(_clientWnd, CD_DebugClient_CompiledCodeTextA, _info.CompiledCodeText);
                SendCopyData(_clientWnd, CD_DebugClient_CompiledCodeDebugInfoA, _info.CompiledCodeDebugInfo);
                return IntPtr.Zero;
            }
            case WM_Debugger_Goodbye:
                handled = true;
                ReplyMessage(IntPtr.Zero);
                Stop(null);
                return IntPtr.Zero;
            case WM_Debugger_Stepped:
            case WM_Debugger_SteppedIntermediate:
                handled = true;
                return Stepped((int)wParam, (int)lParam, msg == WM_Debugger_SteppedIntermediate) ? 1 : 0;
            case WM_Debugger_Exception:
            {
                handled = true;
                var e = _info.Find((int)wParam, (int)lParam);
                IsPaused = true;
                PausedAtCodeLine = e is { Kind: DebugEntryKind.CodeLine };
                ReplyMessage(1);
                RuntimeError?.Invoke(_exceptionText ?? "", e?.FileIndex ?? -1, e?.Line ?? -1);
                return 1;
            }
            case WM_Debugger_SetForegroundWindow:
                handled = true; AllowSetForegroundWindow(ASFW_ANY); ForceForeground(wParam); return IntPtr.Zero;
            case WM_Debugger_CallStackCount:
                handled = true; return IntPtr.Zero;
            case WM_COPYDATA:
            {
                var cds = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
                string s = cds.cbData > 0 ? Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2) : "";
                switch ((int)cds.dwData)
                {
                    case CD_Debugger_ReplyW: _reply = s; break;
                    case CD_Debugger_ExceptionW: _exceptionText = s; break;
                    case CD_Debugger_UninstExeW: UninstExe = s.Length > 0 ? s : null; break;
                    case CD_Debugger_LogMessageW: Log?.Invoke(s); break;
                    case CD_Debugger_TempDirW: _tempDir = s.Contains('\0') ? null : s; break;
                    case CD_Debugger_CallStackW: CallStack?.Invoke(s); break;
                    default: return IntPtr.Zero;
                }
                handled = true;
                return 1;
            }
        }
        return IntPtr.Zero;
    }

    private bool Stepped(int kind, int index, bool intermediate)
    {
        var found = _info.Find(kind, index);
        if (found is not { } e || e.Line < 0) return false;
        LineProcessed?.Invoke(e.FileIndex, e.Line);
        bool pause;
        if (Mode == StepMode.StepOut && e.StepOutMarker) { Mode = StepMode.StepInto; pause = false; }
        else pause = Mode == StepMode.StepInto
                     || (Mode == StepMode.StepOver && !intermediate)
                     || (Mode == StepMode.RunToCursor && (int)_runToCursor.Kind == kind && _runToCursor.Index == index)
                     || IsBreakpoint(e.FileIndex, e.Line);
        if (!pause) return false;
        IsPaused = true;
        PausedAtCodeLine = e.Kind == DebugEntryKind.CodeLine;
        Paused?.Invoke(e.FileIndex, e.Line);
        return true;
    }

    public static void ResetUninstExe() => UninstExe = null;
}
