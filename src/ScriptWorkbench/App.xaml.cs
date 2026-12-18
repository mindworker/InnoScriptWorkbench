using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using ScriptWorkbench.Core.Compiler;
using ScriptWorkbench.Core.Generators;
using ScriptWorkbench.Core.IO;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Core.Settings;
using ScriptWorkbench.Dialogs;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench;

public partial class App : Application
{
    private static readonly string InstanceName = "ScriptWorkbench_" + Environment.UserName;
    private Mutex? _mutex;

    [DllImport("kernel32")] private static extern bool AttachConsole(int pid);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppState.Settings = AppSettings.Load();
        Loc.Set(Loc.Resolve(AppState.Settings.UiLanguage), notify: false);
        AppState.DetectInstallation();
        Ui.RegisterWindowIcons();
        DispatcherUnhandledException += OnUnhandled;

        var args = e.Args;
        if (args.Length > 0)
        {
            var a0 = args[0].ToLowerInvariant();
            if (a0 is "-help" or "/help" or "/?" or "-?" or "--help") { ShowUsage(); Shutdown(0); return; }
            if (a0 is "-compile" or "/cc" or "/compile")
            {
                Shutdown(args.Length == 2 && File.Exists(args[1]) ? CommandLineCompile(args[1]) : Usage(1));
                return;
            }
            if (a0 == "-selftest")
            {
                Shutdown(SelfTest.Run(args.Skip(1).FirstOrDefault()));
                return;
            }
            if (a0 == "-screenshots")
            {
                if (args.Length != 3 || !File.Exists(args[1])) { Shutdown(Usage(1)); return; }
                Loc.Set(Loc.BuiltIn, notify: false);
                Dispatcher.BeginInvoke(async () =>
                {
                    int code;
                    try { code = await ScriptWorkbench.MainWindow.TakeScreenshotsAsync(Path.GetFullPath(args[1]), Path.GetFullPath(args[2])) > 0 ? 0 : 1; }
                    catch (Exception ex) { Console.Error.WriteLine(ex); code = 1; }
                    Shutdown(code);
                });
                return;
            }
            if (a0 is "-wizard" or "/wizard")
            {
                Shutdown(args.Length == 3 ? CommandLineWizard(args[1], args[2]) : Usage(1));
                return;
            }
            if (a0.StartsWith('-') || (a0.StartsWith('/') && a0.Length < 6 && !File.Exists(args[0]))) { Shutdown(Usage(1)); return; }
        }

        // Einzelinstanz: Dateien an das laufende Fenster weitergeben
        _mutex = new Mutex(true, InstanceName, out bool created);
        if (!created)
        {
            if (SendToRunningInstance(args)) { Shutdown(0); return; }
        }
        else StartPipeServer();

        var w = new MainWindow();
        MainWindow = w;
        w.Show();
        w.Startup(args.Where(File.Exists).ToArray());
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _mutex?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Ui.Error(L("Unexpected error: ") + e.Exception.Message + "\n\n" + e.Exception.GetType().Name);
        e.Handled = true;
    }

    // --- Einzelinstanz
    private static bool SendToRunningInstance(string[] args)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", InstanceName, PipeDirection.Out);
            c.Connect(1500);
            using var wr = new StreamWriter(c, Encoding.UTF8);
            wr.WriteLine(args.Length == 0 ? "\u0001activate" : string.Join("\u0000", args.Select(Path.GetFullPath)));
            return true;
        }
        catch { return false; }
    }

    private void StartPipeServer()
    {
        var t = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var s = new NamedPipeServerStream(InstanceName, PipeDirection.In, 1, PipeTransmissionMode.Byte);
                    s.WaitForConnection();
                    using var rd = new StreamReader(s, Encoding.UTF8);
                    var line = rd.ReadLine() ?? "";
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (MainWindow is not MainWindow mw) return;
                        if (line != "\u0001activate") mw.OpenFiles(line.Split('\u0000', StringSplitOptions.RemoveEmptyEntries));
                        mw.BringToFront();
                    });
                }
                catch { Thread.Sleep(500); }
            }
        }) { IsBackground = true, Name = "Einzelinstanz" };
        t.Start();
    }

    // --- Kommandozeile
    private const string UsageText =
        "Script Workbench – editor for Inno Setup scripts\n" +
        "\n" +
        "Usage:\n" +
        "  ScriptWorkbench.exe [File.iss …]\n" +
        "  ScriptWorkbench.exe -compile \"File.iss\"        (also /cc)\n" +
        "  ScriptWorkbench.exe -wizard \"Title\" \"Target.iss\"  (also /wizard)\n" +
        "  ScriptWorkbench.exe -help                        (also /?)\n" +
        "\n" +
        "Exit codes: 0 = OK (also if the wizard is canceled), 1 = invalid parameters, 2 = compiling or saving failed.";

    private static void Out(string s)
    {
        try { Console.WriteLine(s); } catch { }
    }

    private static int Usage(int code)
    {
        ShowUsage();
        return code;
    }

    private static void ShowUsage()
    {
        if (AttachConsole(-1)) { Out(""); Out(L(UsageText)); }
        else MessageBox.Show(UsageText, "Script Workbench", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static int CommandLineCompile(string path)
    {
        bool console = AttachConsole(-1);
        if (console) Out("");
        var inst = AppState.Installation;
        if (inst == null || !File.Exists(inst.IsccPath))
        {
            var msg = Loc.L("Inno Setup (ISCC.exe) was not found. Please specify the directory under Tools ▸ Options ▸ Compiler.");
            if (console) Out(msg); else MessageBox.Show(msg, "Script Workbench", MessageBoxButton.OK, MessageBoxImage.Error);
            return 2;
        }
        path = Path.GetFullPath(path);
        var model = ScriptModel.Parse(ScriptFile.Load(path).Text);
        var dir = Path.GetDirectoryName(path)!;
        var log = new StringBuilder();
        void L(CompilerMessage m) { var t = (m.Level == MessageLevel.Error ? Loc.L("Error: ") : m.Level == MessageLevel.Warning ? Loc.L("Warning: ") : "") + m.Text; log.AppendLine(t); if (console) Out(t); }
        var ok = Task.Run(() => PrePostCompile.RunAsync(PrePostCompile.ReadSteps(model, "PreCompile"), dir, "[PreCompile]", L, CancellationToken.None)).GetAwaiter().GetResult();
        if (!ok) return 2;
        var c = new IsccCompiler(inst);
        c.Message += L;
        var r = Task.Run(() => c.CompileAsync(new CompileOptions
        {
            ScriptPath = path, SignTools = AppState.Settings.SignTools, LowPriority = AppState.Settings.LowPriorityCompile,
        })).GetAwaiter().GetResult();
        if (!r.Success)
        {
            if (!console) MessageBox.Show(Loc.L("Compilation failed.") + "\n\n" + (r.ErrorMessage ?? "") + (r.ErrorLine > 0 ? "\n" + Loc.LF("Line {0}", r.ErrorLine) : ""), "Script Workbench", MessageBoxButton.OK, MessageBoxImage.Error);
            return 2;
        }
        ok = Task.Run(() => PrePostCompile.RunAsync(PrePostCompile.ReadSteps(model, "PostCompile"), dir, "[PostCompile]", L, CancellationToken.None)).GetAwaiter().GetResult();
        if (console) Out(Loc.L("Compilation finished: ") + r.OutputExe);
        return ok ? 0 : 2;
    }

    private static int CommandLineWizard(string title, string target)
    {
        var w = new WizardWindow(title);
        if (w.ShowDialog() != true || w.Result == null) return 0;
        try
        {
            var data = ScriptFile.Encode(WizardScriptGenerator.Generate(w.Result), AppState.Settings.SaveEncoding, null);
            ScriptFile.Save(Path.GetFullPath(target), data, false);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.L("Save failed: ") + ex.Message, "Script Workbench", MessageBoxButton.OK, MessageBoxImage.Error);
            return 2;
        }
    }
}
