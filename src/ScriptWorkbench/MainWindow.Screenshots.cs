using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Dialogs;
using ScriptWorkbench.Documents;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench;

/// <summary>
/// Hidden switch -screenshots &lt;script.iss&gt; &lt;output folder&gt;: renders the main window and the most important
/// dialogs into PNG files for the README. Works without a visible desktop (the windows draw themselves);
/// user settings are not saved.
/// </summary>
public partial class MainWindow
{
    internal static bool ScreenshotMode;

    internal static async Task<int> TakeScreenshotsAsync(string script, string outDir)
    {
        ScreenshotMode = true;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Directory.CreateDirectory(outDir);
        int written = 0;

        var main = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0, Width = 1360, Height = 820 };
        main.Show();
        main.WindowState = WindowState.Normal;
        main.Startup([script]);
        var doc = main._active!;
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        int LineOf(string start) => Array.FindIndex(lines, l => l.TrimStart().StartsWith(start, StringComparison.OrdinalIgnoreCase));

        async Task Shot(Window w, string name)
        {
            await Settle();
            var dpi = VisualTreeHelper.GetDpi(w);
            var root = (FrameworkElement)w.Content;
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bg = w.Background ?? SystemColors.WindowBrush;
                dc.DrawRectangle(bg, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            bmp.Render(dv);
            bmp.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(outDir, name + ".png"));
            enc.Save(fs);
            written++;
        }

        async Task Dialog(Window w, string name, double width, double height)
        {
            w.Owner = null;
            w.ShowInTaskbar = false;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = 40; w.Top = 40;
            w.SizeToContent = SizeToContent.Manual;
            w.Width = width; w.Height = height;
            w.Show();
            await Shot(w, name);
            w.Close();
        }

        // 1. Script editor: [Code] section with syntax highlighting and the structure tree
        doc.ShowView("Script");
        int code = LineOf("[Code]");
        await Settle();
        doc.Editor.TextArea.Caret.Line = code + 3;
        doc.Editor.TextArea.Caret.Column = 1;
        doc.Editor.ScrollToVerticalOffset(Math.Max(0, code - 3) * doc.Editor.TextArea.TextView.DefaultLineHeight);
        await Shot(main, "editor");

        // 2. Visual section editor for [Files]
        doc.ShowView("Files");
        await Shot(main, "section-files");

        // 3. Debugger paused at a breakpoint
        int bp = LineOf("SyncPage.Add('Local folder only')");
        if (bp >= 0 && AppState.Installation != null)
        {
            doc.ShowView("Script");
            doc.Editor.ToggleBreakpoint(bp);
            AppState.Settings.DebugParameters = "/LANG=en /CURRENTUSER"; // skip the language dialog (in memory only)
            _ = main.DebugRunAsync(Core.Debugging.StepMode.Run);
            var until = DateTime.Now.AddSeconds(60);
            while (main._pausedAt.Count == 0 && DateTime.Now < until) await Task.Delay(250);
            if (main._pausedAt.Count > 0)
            {
                await Task.Delay(1500); // call stack and log
                await Shot(main, "debugger");
            }
            else Console.Error.WriteLine("Debugger did not pause at the breakpoint.");
            main._debug?.Terminate();
            until = DateTime.Now.AddSeconds(15);
            while (main._debug is { IsRunning: true } && DateTime.Now < until) { main._debug.CheckTerminated(); await Task.Delay(250); }
            doc.Editor.ToggleBreakpoint(bp);
        }

        // 4. Setup options
        var so = new SetupOptionsWindow(doc, null);
        so.ShowPage("applicationdetails");
        await Dialog(so, "setup-options", 980, 640);

        // 5. Entry properties of a [Files] line
        int fileLine = LineOf("Source: \"samples");
        if (fileLine >= 0 && EntryDialog.Build(doc, "Files", lines[fileLine]) is { } entry)
            await Dialog(entry, "entry-files", entry.Width is > 0 and < 2000 ? entry.Width : 720, entry.Height is > 0 and < 2000 ? entry.Height : 560);

        // 6. Options: syntax colors
        var opt = new OptionsWindow(main, "Inno Styler");
        opt.ShowPageForTest("Inno Styler");
        await Dialog(opt, "options-styler", 860, 600);

        main.Close();
        return written;
    }

    private static async Task Settle()
    {
        for (int i = 0; i < 3; i++)
        {
            await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(200);
        }
    }
}
