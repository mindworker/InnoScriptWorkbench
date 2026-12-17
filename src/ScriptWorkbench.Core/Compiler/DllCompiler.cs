using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ScriptWorkbench.Core.Model;

namespace ScriptWorkbench.Core.Compiler;

/// <summary>
/// Kompiliert über die Compiler-DLL von Inno Setup (ISCmplr.dll, x64 ab Inno Setup 7). Dieser Weg liefert
/// zusätzlich die Debug-Informationen, die der Debugger benötigt.
/// </summary>
public sealed class DllCompiler : IDisposable
{
    private const int iscbReadScript = 1, iscbNotifyStatus = 2, iscbNotifyIdle = 3, iscbNotifySuccess = 4,
        iscbNotifyError = 5, iscbNotifyPreproc = 6;
    private const int iscrSuccess = 0, iscrRequestAbort = 1;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CallbackProc(int code, IntPtr data, IntPtr appData);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CompileScriptProc(IntPtr parameters);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr GetVersionProc();

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);
    [DllImport("kernel32")]
    private static extern bool FreeLibrary(IntPtr h);

    private readonly IntPtr _lib;
    private readonly CompileScriptProc _compile;
    private readonly GetVersionProc _getVersion;
    private volatile bool _abort;

    public event Action<CompilerMessage>? Message;
    /// <summary>Fortschritt der Kompression (aktuell, maximal).</summary>
    public event Action<long, long>? Progress;

    public DllCompiler(InnoSetupInstallation inst)
    {
        if (!Environment.Is64BitProcess) throw new PlatformNotSupportedException("Nur 64-Bit");
        _lib = LoadLibraryExW(inst.CompilerDllPath, IntPtr.Zero, 0x8 /* LOAD_WITH_ALTERED_SEARCH_PATH */);
        if (_lib == IntPtr.Zero)
            throw new InvalidOperationException(LF("ISCmplr.dll konnte nicht geladen werden (Fehler {0}). Die DLL muss 64-Bit sein (Inno Setup 7).", Marshal.GetLastWin32Error()));
        _compile = Marshal.GetDelegateForFunctionPointer<CompileScriptProc>(NativeLibrary.GetExport(_lib, "ISDllCompileScriptW"));
        _getVersion = Marshal.GetDelegateForFunctionPointer<GetVersionProc>(NativeLibrary.GetExport(_lib, "ISDllGetVersion"));
    }

    /// <summary>BinVersion des Compilers; Setup verlangt beim Debuggen dieselbe.</summary>
    public uint BinVersion
    {
        get
        {
            var p = _getVersion();
            return (uint)Marshal.ReadInt32(p, IntPtr.Size * 2);
        }
    }

    public string VersionText
    {
        get
        {
            var p = _getVersion();
            return Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(p, IntPtr.Size)) ?? "";
        }
    }

    public void Abort() => _abort = true;

    public CompileResult Compile(CompileOptions o)
    {
        _abort = false;
        var result = new CompileResult { CompilerBinVersion = BinVersion };
        var sw = Stopwatch.StartNew();
        var text = o.ScriptText ?? File.ReadAllText(o.ScriptPath);
        var lines = ScriptModel.SplitLines(text).Select(l => l.Text).ToList();
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        int cur = 0;
        IntPtr curLine = IntPtr.Zero;

        CallbackProc cb = (code, data, _) =>
        {
            try
            {
                switch (code)
                {
                    case iscbReadScript:
                        if (Marshal.ReadInt32(data, 0) != 0) cur = 0;
                        if (curLine != IntPtr.Zero) { Marshal.FreeHGlobal(curLine); curLine = IntPtr.Zero; }
                        if (cur < lines.Count)
                        {
                            curLine = Marshal.StringToHGlobalUni(lines[cur++]);
                            Marshal.WriteIntPtr(data, 8, curLine);
                        }
                        break;
                    case iscbNotifyStatus:
                    {
                        var msg = Marshal.PtrToStringUni(Marshal.ReadIntPtr(data, 0)) ?? "";
                        bool warn = Marshal.ReadInt32(data, 8) != 0;
                        Message?.Invoke(new CompilerMessage(DateTime.Now, warn ? MessageLevel.Warning : MessageLevel.Info, msg.TrimEnd()));
                        break;
                    }
                    case iscbNotifyIdle:
                        Progress?.Invoke((uint)Marshal.ReadInt32(data, 0), (uint)Marshal.ReadInt32(data, 4));
                        if (_abort) return iscrRequestAbort;
                        break;
                    case iscbNotifyPreproc:
                    {
                        var p = Marshal.ReadIntPtr(data, 8);
                        result.IncludedFiles.Clear();
                        while (p != IntPtr.Zero)
                        {
                            var s = Marshal.PtrToStringUni(p);
                            if (string.IsNullOrEmpty(s)) break;
                            result.IncludedFiles.Add(s);
                            p += (s.Length + 1) * 2;
                        }
                        break;
                    }
                    case iscbNotifySuccess:
                    {
                        result.OutputExe = Marshal.PtrToStringUni(Marshal.ReadIntPtr(data, 0));
                        var dbg = Marshal.ReadIntPtr(data, 8);
                        int size = Marshal.ReadInt32(data, 16);
                        if (dbg != IntPtr.Zero && size > 0)
                        {
                            result.DebugInfo = new byte[size];
                            Marshal.Copy(dbg, result.DebugInfo, 0, size);
                        }
                        break;
                    }
                    case iscbNotifyError:
                    {
                        var em = Marshal.ReadIntPtr(data, 0);
                        if (em == IntPtr.Zero) result.Aborted = true;
                        else result.ErrorMessage = Marshal.PtrToStringUni(em);
                        var ef = Marshal.ReadIntPtr(data, 8);
                        result.ErrorFile = ef == IntPtr.Zero ? null : Marshal.PtrToStringUni(ef);
                        result.ErrorLine = Marshal.ReadInt32(data, 16);
                        break;
                    }
                }
            }
            catch { return iscrRequestAbort; }
            return iscrSuccess;
        };

        var options = new StringBuilder();
        foreach (var t in o.SignTools) options.Append("SignTool-").Append(t.Name).Append('=').Append(t.Command).Append('\0');
        if (o.OutputDisabled) options.Append("Output=no\0");
        options.Append('\0');

        var src = Marshal.StringToHGlobalUni(Path.GetDirectoryName(Path.GetFullPath(o.ScriptPath)) + "\\");
        var opt = Marshal.StringToHGlobalUni(options.ToString());
        var prm = Marshal.AllocHGlobal(48);
        try
        {
            for (int i = 0; i < 48; i += 8) Marshal.WriteInt64(prm, i, 0);
            Marshal.WriteInt32(prm, 0, 48);
            Marshal.WriteIntPtr(prm, 8, IntPtr.Zero);
            Marshal.WriteIntPtr(prm, 16, src);
            Marshal.WriteIntPtr(prm, 24, Marshal.GetFunctionPointerForDelegate(cb));
            Marshal.WriteIntPtr(prm, 32, IntPtr.Zero);
            Marshal.WriteIntPtr(prm, 40, opt);
            var rc = _compile(prm);
            GC.KeepAlive(cb);
            result.Success = rc == 0;
            if (rc == 3) result.ErrorMessage = L("Es läuft bereits eine Kompilierung.");
            if (rc == 1) result.ErrorMessage = L("Ungültige Parameter an den Compiler.");
        }
        finally
        {
            Marshal.FreeHGlobal(prm); Marshal.FreeHGlobal(src); Marshal.FreeHGlobal(opt);
            if (curLine != IntPtr.Zero) Marshal.FreeHGlobal(curLine);
        }
        sw.Stop();
        result.Elapsed = sw.Elapsed;
        return result;
    }

    public void Dispose() { if (_lib != IntPtr.Zero) FreeLibrary(_lib); }
}
