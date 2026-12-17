using System.Text;
using System.Windows;
using System.Windows.Controls;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Dialogs;
using ScriptWorkbench.Documents;
using ScriptWorkbench.Views;

namespace ScriptWorkbench.Infrastructure;

/// <summary>
/// Versteckter Schalter -selftest [Protokolldatei]: baut alle Ansichten und Dialoge mit echten Einträgen
/// aus den Inno-Setup-Beispielen auf, ohne sie anzuzeigen. Exit-Code 0 = alles in Ordnung.
/// </summary>
internal static class SelfTest
{
    public static int Run(string? logPath)
    {
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var log = new StringBuilder();
        int ok = 0, fail = 0;
        void Check(string what, Func<object?> build)
        {
            try
            {
                var o = build();
                if (o is Window w)
                {
                    // Layout erzwingen, ohne das Fenster zu zeigen
                    if (w.Content is UIElement c) { c.Measure(new Size(w.Width is > 0 and < 5000 ? w.Width : 800, w.Height is > 0 and < 5000 ? w.Height : 600)); c.Arrange(new Rect(c.DesiredSize)); }
                    w.Close();
                }
                else if (o is FrameworkElement fe) { fe.Measure(new Size(1000, 700)); fe.Arrange(new Rect(0, 0, 1000, 700)); }
                ok++;
            }
            catch (Exception ex)
            {
                fail++;
                log.AppendLine($"FEHLER {what}: {ex.GetType().Name}: {ex.Message}");
                log.AppendLine("   " + ex.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("ScriptWorkbench"))?.Trim());
            }
        }

        var inst = AppState.Installation;
        var examples = inst != null && Directory.Exists(inst.ExamplesDirectory)
            ? Directory.GetFiles(inst.ExamplesDirectory, "*.iss") : [];

        var langs = Loc.Available().Select(l => l.Code).ToList();
        foreach (var lang in langs)
        {
        Loc.Set(lang, notify: false);
        Loc.Missing.Clear();
        log.AppendLine($"--- Sprache {lang}");

        foreach (var file in examples)
        {
            ScriptDocument? doc = null;
            Check($"Öffnen {Path.GetFileName(file)}", () => doc = ScriptDocument.Open(file));
            if (doc == null) continue;
            var model = doc.Model;
            foreach (var sec in model.Sections.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (sec.Equals("Code", StringComparison.OrdinalIgnoreCase)) continue;
                if (ScriptModel.IsEntrySection(sec))
                {
                    Check($"Ansicht [{sec}] in {Path.GetFileName(file)}", () => new SectionView(doc, sec));
                    foreach (var line in model.LinesOfSection(sec).Where(l => l.Kind == LineKind.Entry).Take(4))
                        Check($"Eigenschaften [{sec}] {Path.GetFileName(file)} Z{line.Index + 1}", () => EntryDialog.Build(doc, sec, line.Text));
                }
                else if (sec.Equals("Messages", StringComparison.OrdinalIgnoreCase) || sec.Equals("CustomMessages", StringComparison.OrdinalIgnoreCase))
                    Check($"Ansicht [{sec}] in {Path.GetFileName(file)}", () => new SectionView(doc, sec));
            }
            foreach (var (id, _) in SetupOptionsView.Categories)
                Check($"Setup-Optionen {id} in {Path.GetFileName(file)}", () => new SetupOptionsView(doc, "Setup:" + id));
            Check($"Sprachoptionen in {Path.GetFileName(file)}", () => new SetupOptionsView(doc, "LangOptions"));
            Check($"Setup-Optionen-Fenster in {Path.GetFileName(file)}", () =>
            {
                var w = new SetupOptionsWindow(doc, null);
                foreach (var (id, _) in SetupOptionsView.Categories) w.ShowPage(id);
                w.ShowPage("LangOptions");
                if (doc.Text != ScriptDocument.Open(file).Text) throw new InvalidOperationException("Skript wurde ohne OK verändert");
                return w;
            });
        }

        var empty = ScriptDocument.New("");
        foreach (var sec in ScriptModel.EntrySections)
        {
            Check($"Leere Ansicht [{sec}]", () => new SectionView(empty, sec));
            Check($"Neuer Eintrag [{sec}]", () => EntryDialog.Build(empty, sec, null));
        }

        Check("Neues Projekt", () => new NewProjectDialog());
        Check("Assistent", () => new WizardWindow(null));
        Check("About", () => new AboutWindow());
        Check("Program Help", () => new ProgramHelpWindow([]));
        Check("Liste bearbeiten", () => new ListEditDialog("T", "D", "A", "B", [("a", "b")], null));

        var main = new MainWindow();
        Check("Optionen (alle Seiten)", () =>
        {
            foreach (var page in new[] { "General", "Display", "Editor", "Fonts & Colors", "Inno Styler", "Pascal Styler", "Keyboard shortcuts", "Compiler", "Code Signing", "File Association" })
            {
                var w = new OptionsWindow(main, page);
                w.ShowPageForTest(page);
                if (w.Content is UIElement c) { c.Measure(new Size(820, 600)); c.Arrange(new Rect(0, 0, 820, 600)); }
                w.Close();
            }
            return null;
        });
        Check($"Sprache im Betrieb umschalten ({lang})", () => { main.ApplyLanguage(); return null; });
        main.Close();
        if (lang != Loc.BuiltIn)
            foreach (var m in Loc.Missing.OrderBy(x => x)) log.AppendLine($"OHNE ÜBERSETZUNG ({lang}): {m.Replace("\n", " | ")}");
        }
        Loc.Set(Loc.Resolve(AppState.Settings.UiLanguage), notify: false);

        log.Insert(0, $"Selbsttest: {ok} in Ordnung, {fail} Fehler, {examples.Length} Beispielskripte, Sprachen: {string.Join(", ", langs)}{Environment.NewLine}");
        if (logPath != null) File.WriteAllText(logPath, log.ToString());
        return fail == 0 ? 0 : 1;
    }
}
