using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using ScriptWorkbench.Core.Compiler;
using ScriptWorkbench.Core.IO;
using ScriptWorkbench.Core.Settings;
using ScriptWorkbench.Editor;
using ScriptWorkbench.Infrastructure;
using ScriptWorkbench.Views;

namespace ScriptWorkbench.Dialogs;

/// <summary>Programmeinstellungen: Baum links, Seiten rechts. Änderungen gelten erst mit OK.</summary>
public sealed class OptionsWindow : Window
{
    private readonly MainWindow _main;
    private AppSettings _s;
    private readonly TreeView _tree = new();
    private readonly ContentControl _page = new();
    private readonly Dictionary<string, Func<FrameworkElement>> _pages = new();

    public OptionsWindow(MainWindow main, string? startPage)
    {
        _main = main;
        _s = AppSettings.Import(AppState.Settings.Export());
        Ui.ApplyDialogStyle(this);
        Title = L("Optionen");
        Width = 820; Height = 600; MinWidth = 700; MinHeight = 480;
        ResizeMode = ResizeMode.CanResizeWithGrip;

        var root = new DockPanel();
        var bar = new Border { Style = (Style)FindResource("ButtonBar") };
        var bd = new DockPanel();
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        Button B(Panel p, string t, Action a, bool def = false, bool cancel = false)
        {
            var b = new Button { Content = t, Margin = new Thickness(0, 0, 8, 0), IsDefault = def, IsCancel = cancel };
            b.Click += (_, _) => a();
            p.Children.Add(b);
            return b;
        }
        B(left, L("Zurücksetzen"), () =>
        {
            if (!Ui.Ask(L("Alle Einstellungen auf die Vorgaben zurücksetzen? Zuletzt geöffnete Dateien und Sign-Tools bleiben erhalten."))) return;
            var keep = _s; _s = new AppSettings { RecentFiles = keep.RecentFiles, SignTools = keep.SignTools, CompilerDirectory = keep.CompilerDirectory };
            ShowPage(CurrentPage);
        });
        B(left, "Importieren …", () =>
        {
            var p = Ui.PickFile("Einstellungen (*.json)|*.json"); if (p == null) return;
            try { _s = AppSettings.Import(File.ReadAllText(p)); ShowPage(CurrentPage); } catch (Exception ex) { Ui.Error(L("Import fehlgeschlagen: ") + ex.Message); }
        });
        B(left, "Exportieren …", () =>
        {
            var p = Ui.PickSaveFile("Einstellungen (*.json)|*.json", "ScriptWorkbench-Einstellungen.json", null, ".json"); if (p == null) return;
            File.WriteAllText(p, _s.Export());
        });
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        B(right, "OK", Accept, def: true);
        B(right, L("Abbrechen"), () => DialogResult = false, cancel: true);
        DockPanel.SetDock(right, Dock.Right);
        bd.Children.Add(right); bd.Children.Add(left);
        bar.Child = bd;
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);

        _tree.Width = 200;
        _tree.BorderThickness = new Thickness(0, 0, 1, 0);
        _tree.BorderBrush = (Brush)FindResource("LineBrush");
        _tree.Padding = new Thickness(4, 8, 4, 8);
        _tree.Background = Brushes.White;
        DockPanel.SetDock(_tree, Dock.Left);
        root.Children.Add(_tree);
        root.Children.Add(new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;

        AddPage("Allgemein", GeneralPage);
        AddPage("Anzeige", DisplayPage);
        var editor = AddPage("Editor", EditorPage);
        AddPage("Schriften & Farben", FontsPage, editor);
        AddPage("Inno-Styler", () => StylerPage(true), editor);
        AddPage("Pascal-Styler", () => StylerPage(false), editor);
        AddPage("Tastenkürzel", ShortcutsPage);
        AddPage("Compiler", CompilerPage);
        AddPage("Code-Signing", SigningPage);
        AddPage("Dateizuordnung", AssociationPage);
        _tree.SelectedItemChanged += (_, e) => { if (e.NewValue is TreeViewItem { Tag: string k }) ShowPage(k); };
        Loaded += (_, _) => Select(startPage ?? "Allgemein");
    }

    private string CurrentPage = "Allgemein";

    private TreeViewItem AddPage(string title, Func<FrameworkElement> build, TreeViewItem? parent = null)
    {
        _pages[title] = build;
        var it = new TreeViewItem { Header = L(title), Tag = title, Padding = new Thickness(2, 3, 2, 3), IsExpanded = true };
        if (parent != null) parent.Items.Add(it); else _tree.Items.Add(it);
        return it;
    }

    private void Select(string key)
    {
        foreach (var it in All(_tree.Items)) if ((string)it.Tag == key) { it.IsSelected = true; return; }
    }

    private static IEnumerable<TreeViewItem> All(ItemCollection items)
    {
        foreach (TreeViewItem i in items) { yield return i; foreach (var c in All(i.Items)) yield return c; }
    }

    internal void ShowPageForTest(string key) => ShowPage(key);

    private void ShowPage(string key)
    {
        CurrentPage = key;
        if (_pages.TryGetValue(key, out var b)) _page.Content = b();
    }

    // --- Seitenbau
    private sealed class Page
    {
        public readonly StackPanel Root = new() { Margin = new Thickness(24, 18, 24, 18), MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left };
        private Grid? _grid;
        public Page(string title, string? hint)
        {
            Root.Children.Add(new TextBlock { Text = L(title), Style = (Style)Application.Current.FindResource("PageTitle") });
            if (hint != null) Root.Children.Add(new TextBlock { Text = L(hint), Style = (Style)Application.Current.FindResource("PageHint") });
        }
        public void Group(string t) { Root.Children.Add(new TextBlock { Text = t, Style = (Style)Application.Current.FindResource("GroupTitle") }); _grid = null; }
        public CheckBox Check(string text, bool v, Action<bool> set)
        {
            var c = new CheckBox { Content = text, IsChecked = v };
            c.Click += (_, _) => set(c.IsChecked == true);
            Root.Children.Add(c); _grid = null;
            return c;
        }
        public void Field(string label, FrameworkElement c)
        {
            if (_grid == null)
            {
                _grid = new Grid();
                _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
                _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Root.Children.Add(_grid);
            }
            _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int r = _grid.RowDefinitions.Count - 1;
            var l = new Label { Content = label, Target = c, Padding = new Thickness(0, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(l, r);
            c.Margin = new Thickness(0, 3, 0, 3);
            Grid.SetRow(c, r); Grid.SetColumn(c, 1);
            _grid.Children.Add(l); _grid.Children.Add(c);
        }
        public ComboBox Combo<T>(string label, (T Value, string Text)[] items, T current, Action<T> set)
        {
            var cb = new ComboBox { ItemsSource = items.Select(i => L(i.Text)).ToList(), SelectedIndex = Math.Max(0, Array.FindIndex(items, i => Equals(i.Value, current))) };
            cb.SelectionChanged += (_, _) => { if (cb.SelectedIndex >= 0) set(items[cb.SelectedIndex].Value); };
            Field(label, cb);
            return cb;
        }
        public TextBox Text(string label, string v, Action<string> set, double width = double.NaN)
        {
            var t = new TextBox { Text = v, Width = width, HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left };
            t.TextChanged += (_, _) => set(t.Text);
            Field(label, t);
            return t;
        }
        public TextBox Int(string label, int v, Action<int> set, int min, int max)
        {
            var t = new TextBox { Text = v.ToString(), Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
            t.TextChanged += (_, _) => { if (int.TryParse(t.Text, out var n) && n >= min && n <= max) set(n); };
            Field(label, t);
            return t;
        }
        public void Add(UIElement e) { Root.Children.Add(e); _grid = null; }
    }

    private FrameworkElement GeneralPage()
    {
        var p = new Page("Allgemein", null);
        p.Group(L("Sprache"));
        var langs = Loc.Available().Select(a => (a.Code, a.Name)).Prepend(("", L("Systemsprache"))).ToArray();
        p.Combo(L("Sprache der Oberfläche"), langs, _s.UiLanguage, v => _s.UiLanguage = v);
        p.Group(L("Beim Start"));
        p.Combo(L("Beim Start"), [(StartupAction.ShowNewProjectDialog, "Dialog „Neues Projekt“ zeigen"), (StartupAction.OpenLastScript, L("Zuletzt geöffnetes Skript öffnen")), (StartupAction.BlankScript, L("Leeres Skript"))],
            _s.Startup, v => _s.Startup = v);
        var views = new[] { ("Script", "Skript") }.Concat(SectionColumns.TreeOrder.Where(x => x != "Code").Select(x => (x, SectionColumns.Title(x)))).ToArray();
        p.Combo(L("Ansicht nach dem Öffnen"), views, _s.StartupSection, v => _s.StartupSection = v);
        p.Group(L("Schreibweise und Speichern"));
        p.Combo(L("Schreibweise für Ja/Nein"), [(BoolStyle.YesNo, "yes / no"), (BoolStyle.TrueFalse, "true / false"), (BoolStyle.OneZero, "1 / 0")], _s.BoolStyle, v => _s.BoolStyle = v);
        p.Combo(L("Kodierung neuer Skripte"), [(SaveEncoding.Auto, "Auto (ANSI, sonst UTF-8)"), (SaveEncoding.Utf8, "UTF-8")], _s.SaveEncoding, v => _s.SaveEncoding = v);
        p.Check(L("Vollständigen Pfad in der Titelleiste anzeigen"), _s.FullPathInTitle, v => _s.FullPathInTitle = v);
        p.Check(L("Vor dem Kompilieren automatisch speichern"), _s.AutoSaveBeforeCompile, v => _s.AutoSaveBeforeCompile = v);
        p.Check(L("Beim Speichern eine Sicherung (.~iss) anlegen"), _s.BackupOnSave, v => _s.BackupOnSave = v);
        p.Check(L("Rückgängig auch nach dem Speichern erlauben"), _s.UndoAfterSave, v => _s.UndoAfterSave = v);
        p.Check(L("Pfade relativ zum Skript eintragen"), _s.UseRelativePaths, v => _s.UseRelativePaths = v);
        p.Check(L("Vor dem Kompilieren die Syntaxprüfung ausführen"), _s.VerifyCompiledScript, v => _s.VerifyCompiledScript = v);
        p.Group(L("Debugger"));
        p.Check(L("Bei Laufzeitfehlern anhalten und melden"), _s.PauseOnExceptions, v => _s.PauseOnExceptions = v);
        p.Check(L("Setup beim Debuggen als Administrator starten"), _s.RunAsAdminWhenDebugging, v => _s.RunAsAdminWhenDebugging = v);
        p.Group(L("Vorlagen"));
        p.Add(new TextBlock { Text = L("Mehrere Ordner durch ; trennen. Die Skripte darin erscheinen im Dialog „Neues Projekt“."), Style = (Style)FindResource("PageHint") });
        var tf = p.Text(L("Vorlagen-Ordner"), string.Join(";", _s.TemplateFolders), v => _s.TemplateFolders = v.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList());
        return p.Root;
    }

    private FrameworkElement DisplayPage()
    {
        var p = new Page("Anzeige", null);
        p.Group(L("Tabs"));
        p.Combo(L("Schließen-Knopf"), [(TabCloseMode.ActiveTab, "Nur am aktiven Tab"), (TabCloseMode.TabBar, L("Am Ende der Tab-Leiste")), (TabCloseMode.Both, "Beides")], _s.TabClose, v => _s.TabClose = v);
        p.Check(L("Dateisymbole auf den Tabs"), _s.TabIcons, v => _s.TabIcons = v);
        p.Group(L("Abschnittsansichten"));
        p.Check(L("Gitternetzlinien anzeigen"), _s.GridLines, v => _s.GridLines = v);
        p.Check(L("Kommentar- und ISPP-Zeilen als eigene Zeilen anzeigen"), _s.ShowCommentsInSections, v => _s.ShowCommentsInSections = v);
        p.Group(L("Symbolleisten"));
        p.Combo(L("Symbolgröße"), [(16, "16 Pixel"), (20, "20 Pixel"), (24, "24 Pixel")], _s.ToolbarIconSize, v => _s.ToolbarIconSize = v);
        p.Combo(L("Beschriftung"), [("IconsOnly", "Nur Symbole"), ("IconsSelectiveText", L("Symbole, ausgewählte mit Text")), ("IconsText", L("Symbole mit Text")), ("TextOnly", "Nur Text")],
            _s.ToolbarTextMode, v => _s.ToolbarTextMode = v);
        p.Check(L("Symbolleisten fixieren"), _s.LockToolbars, v => _s.LockToolbars = v);
        p.Check(L("Statusleiste anzeigen"), _s.ShowEditorStatus, v => _s.ShowEditorStatus = v);
        return p.Root;
    }

    private FrameworkElement EditorPage()
    {
        var p = new Page("Editor", null);
        p.Group(L("Eingabe"));
        p.Int(L("Tab-Breite"), _s.TabWidth, v => _s.TabWidth = v, 1, 16);
        p.Check(L("Tabs in Leerzeichen umwandeln"), _s.TabsToSpaces, v => _s.TabsToSpaces = v);
        p.Check(L("Automatisch einrücken"), _s.AutoIndent, v => _s.AutoIndent = v);
        p.Check(L("Cursor hinter dem Zeilenende erlauben"), _s.CursorBeyondEol, v => _s.CursorBeyondEol = v);
        p.Check(L("Vervollständigung automatisch öffnen (sonst Strg+Leertaste)"), _s.AutoComplete, v => _s.AutoComplete = v);
        p.Group(L("Darstellung"));
        p.Check(L("Syntax hervorheben"), _s.SyntaxHighlighting, v => _s.SyntaxHighlighting = v);
        p.Check(L("Syntaxfehler unterstreichen"), _s.UnderlineErrors, v => _s.UnderlineErrors = v);
        p.Check(L("Zeilennummern"), _s.ShowLineNumbers, v => _s.ShowLineNumbers = v);
        p.Check(L("Aktive Zeile hervorheben"), _s.HighlightCurrentLine, v => _s.HighlightCurrentLine = v);
        p.Check(L("Zeilen umbrechen"), _s.WordWrap, v => _s.WordWrap = v);
        p.Check(L("Rechten Rand anzeigen"), _s.ShowRightMargin, v => _s.ShowRightMargin = v);
        p.Int(L("Rechter Rand bei Spalte"), _s.RightMargin, v => _s.RightMargin = v, 20, 400);
        return p.Root;
    }

    private FrameworkElement FontsPage()
    {
        var p = new Page("Schriften & Farben", null);
        var fonts = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(f => f).ToList();
        var fc = new ComboBox { ItemsSource = fonts, Text = _s.FontFamily, IsEditable = true };
        fc.LostFocus += (_, _) => _s.FontFamily = fc.Text;
        fc.SelectionChanged += (_, _) => { if (fc.SelectedItem is string s) { _s.FontFamily = s; } };
        p.Field("Schrift", fc);
        p.Int(L("Größe"), (int)_s.FontSize, v => _s.FontSize = v, 6, 40);
        p.Group(L("Farben (als #RRGGBB)"));
        ColorField(p, "Hintergrund", _s.EditorBackground, v => _s.EditorBackground = v);
        ColorField(p, "Text", _s.EditorForeground, v => _s.EditorForeground = v);
        ColorField(p, L("Aktive Zeile"), _s.CurrentLineColor, v => _s.CurrentLineColor = v);
        ColorField(p, "Cursor", _s.CaretColor, v => _s.CaretColor = v);
        return p.Root;
    }

    private static void ColorField(Page p, string label, string value, Action<string> set)
    {
        var swatch = new Border { Width = 22, Height = 18, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Margin = new Thickness(6, 0, 0, 0) };
        var tb = new TextBox { Text = value, Width = 90 };
        void Upd() { try { swatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(tb.Text)); set(tb.Text); } catch { } }
        tb.TextChanged += (_, _) => Upd();
        Upd();
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(tb); sp.Children.Add(swatch);
        p.Field(label, sp);
    }

    private static readonly Dictionary<string, string> StyleNames = new()
    {
        ["Default"] = "Standardtext", ["Section"] = "Abschnitt", ["Directive"] = "Direktive", ["Parameter"] = "Parametername", ["String"] = "Zeichenkette",
        ["Constant"] = "Konstante", ["Flag"] = "Flag", ["Comment"] = "Kommentar", ["Preprocessor"] = "ISPP", ["Number"] = "Zahl", ["Error"] = "Fehler",
        ["Keyword"] = "Schlüsselwort", ["Symbol"] = "Symbol",
    };

    private FrameworkElement StylerPage(bool inno)
    {
        var dict = inno ? _s.InnoStyles : _s.PascalStyles;
        var p = new Page(inno ? "Inno-Styler" : "Pascal-Styler", inno ? "Farben für die Inno-Abschnitte des Skripts." : "Farben für den [Code]-Abschnitt.");
        var list = new ListBox { Height = 180, Width = 220, HorizontalAlignment = HorizontalAlignment.Left, BorderBrush = (Brush)FindResource("LineBrush") };
        foreach (var k in dict.Keys) list.Items.Add(new ListBoxItem { Content = L(StyleNames.GetValueOrDefault(k, k)), Tag = k });
        var editPanel = new StackPanel { Margin = new Thickness(16, 0, 0, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(list); row.Children.Add(editPanel);
        p.Add(row);
        var sample = new ScriptEditor { Height = 150, Margin = new Thickness(0, 14, 0, 0), IsReadOnly = true, BorderBrush = (Brush)FindResource("LineBrush"), BorderThickness = new Thickness(1) };
        sample.Text = inno
            ? "[Setup]\r\n; Kommentar\r\nAppName=Beispiel\r\n#define Version \"1.0\"\r\n\r\n[Files]\r\nSource: \"app.exe\"; DestDir: \"{app}\"; Flags: ignoreversion\r\n"
            : "[Code]\r\n// Kommentar\r\nfunction InitializeSetup: Boolean;\r\nbegin\r\n  Result := MsgBox('Weiter?', mbConfirmation, MB_YESNO) = IDYES;\r\n  { Ende }\r\nend;\r\n";
        void Preview() => sample.ApplySettings(_s);
        Preview();
        p.Add(sample);
        list.SelectionChanged += (_, _) =>
        {
            editPanel.Children.Clear();
            if (list.SelectedItem is not ListBoxItem { Tag: string k }) return;
            var st = dict[k];
            var fg = new TextBox { Text = st.Foreground, Width = 90 };
            var bg = new TextBox { Text = st.Background ?? "", Width = 90 };
            fg.TextChanged += (_, _) => { st.Foreground = fg.Text; TryPreview(); };
            bg.TextChanged += (_, _) => { st.Background = bg.Text.Trim().Length == 0 ? null : bg.Text; TryPreview(); };
            editPanel.Children.Add(new TextBlock { Text = L("Vordergrund (#RRGGBB)") }); editPanel.Children.Add(fg);
            editPanel.Children.Add(new TextBlock { Text = L("Hintergrund (leer = keiner)"), Margin = new Thickness(0, 8, 0, 0) }); editPanel.Children.Add(bg);
            foreach (var (t, get, set) in new (string, Func<bool>, Action<bool>)[]
                     { ("Fett", () => st.Bold, v => st.Bold = v), ("Kursiv", () => st.Italic, v => st.Italic = v), ("Unterstrichen", () => st.Underline, v => st.Underline = v) })
            {
                var c = new CheckBox { Content = t, IsChecked = get() };
                c.Click += (_, _) => { set(c.IsChecked == true); TryPreview(); };
                editPanel.Children.Add(c);
            }
        };
        void TryPreview() { try { Preview(); } catch { } }
        list.SelectedIndex = 0;
        return p.Root;
    }

    private FrameworkElement ShortcutsPage()
    {
        var p = new Page("Tastenkürzel", "Kürzel im Format Ctrl+Shift+F9, F5 oder Alt+X. Ein leeres Feld entfernt das Kürzel.");
        var grid = new DataGrid { Height = 380, IsReadOnly = false, HeadersVisibility = DataGridHeadersVisibility.Column, CanUserAddRows = false };
        var paths = new Dictionary<string, string>();
        void Walk(ItemsControl parent, string path)
        {
            foreach (var mi in parent.Items.OfType<MenuItem>())
            {
                var h = (mi.Header as string ?? "").Replace("_", "");
                if (mi.Command is AppCommand ac) paths.TryAdd(ac.Id, path);
                if (mi.Items.Count > 0) Walk(mi, path.Length == 0 ? h : path + " › " + h);
            }
        }
        Walk(_main.MainMenu, "");
        var rows = _main.AllCommands.Select(c => new ShortcutRow
        {
            Id = c.Id, Text = c.PlainText.TrimEnd(' ', '.', '…'), Menu = paths.GetValueOrDefault(c.Id, "Symbolleiste"), Gesture = _s.Shortcuts.TryGetValue(c.Id, out var g) ? g : c.DefaultGesture ?? "",
        }).OrderBy(r => r.Menu).ThenBy(r => r.Text).ToList();
        grid.ItemsSource = rows;
        grid.Columns.Add(new DataGridTextColumn { Header = L("Menü"), Binding = new System.Windows.Data.Binding(nameof(ShortcutRow.Menu)), IsReadOnly = true, Width = 170 });
        grid.Columns.Add(new DataGridTextColumn { Header = L("Befehl"), Binding = new System.Windows.Data.Binding(nameof(ShortcutRow.Text)), IsReadOnly = true, Width = 230 });
        grid.Columns.Add(new DataGridTextColumn { Header = L("Kürzel"), Binding = new System.Windows.Data.Binding(nameof(ShortcutRow.Gesture)), Width = 150 });
        grid.CellEditEnding += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            foreach (var r in rows)
            {
                var def = _main.AllCommands.First(c => c.Id == r.Id).DefaultGesture ?? "";
                if (r.Gesture == def) _s.Shortcuts.Remove(r.Id); else _s.Shortcuts[r.Id] = r.Gesture;
            }
        });
        p.Add(grid);
        return p.Root;
    }

    private sealed class ShortcutRow
    {
        public string Id { get; set; } = "";
        public string Text { get; set; } = "";
        public string Menu { get; set; } = "";
        public string Gesture { get; set; } = "";
    }

    private FrameworkElement CompilerPage()
    {
        var p = new Page("Compiler", "Inno Setup 7 wird automatisch gefunden. Ein anderes Verzeichnis lässt sich hier festlegen.");
        var info = new TextBlock { Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        var tb = new TextBox { Text = _s.CompilerDirectory ?? AppState.Installation?.Directory ?? "" };
        void Check()
        {
            var inst = InnoSetupInstallation.FromDirectory(tb.Text.Trim());
            info.Text = inst == null ? L("In diesem Verzeichnis wurde keine ISCC.exe gefunden.") :
                LF("Gefunden: Inno Setup {0}", inst.Version) + (inst.MajorVersion >= 7 ? "" : L(" – der Debugger benötigt Inno Setup 7 (64-Bit-Compiler-DLL)."));
            info.Foreground = inst == null ? (Brush)FindResource("ErrorBrush") : (Brush)FindResource("InkBrush");
            _s.CompilerDirectory = tb.Text.Trim().Length == 0 ? null : tb.Text.Trim();
        }
        tb.TextChanged += (_, _) => Check();
        var btn = new Button { Content = "…", MinWidth = 30, Margin = new Thickness(4, 0, 0, 0) };
        btn.Click += (_, _) => { if (Ui.PickFolder(tb.Text) is { } d) tb.Text = d; };
        var dp = new DockPanel();
        DockPanel.SetDock(btn, Dock.Right);
        dp.Children.Add(btn); dp.Children.Add(tb);
        p.Field("Inno-Setup-Verzeichnis", dp);
        p.Add(info);
        var found = InnoSetupInstallation.FindAll();
        if (found.Count > 0)
        {
            p.Group(L("Gefundene Installationen"));
            foreach (var f in found)
            {
                var b = new Button { Content = LF("Inno Setup {0} – {1}", f.Version, f.Directory), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 2), HorizontalContentAlignment = HorizontalAlignment.Left };
                var dir = f.Directory;
                b.Click += (_, _) => tb.Text = dir;
                p.Add(b);
            }
        }
        p.Group(L("Kompilieren"));
        p.Check(L("Mit niedriger Priorität kompilieren"), _s.LowPriorityCompile, v => _s.LowPriorityCompile = v);
        Check();
        return p.Root;
    }

    private FrameworkElement SigningPage()
    {
        var p = new Page("Code-Signing", "Sign-Tools werden an den Compiler übergeben und im Skript mit SignTool=Name verwendet.");
        var list = new ListBox { Height = 200, BorderBrush = (Brush)FindResource("LineBrush") };
        void Fill() { list.Items.Clear(); foreach (var t in _s.SignTools) list.Items.Add($"{t.Name}  =  {t.Command}"); }
        Fill();
        p.Add(list);
        var b = new Button { Content = L("Bearbeiten …"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        b.Click += (_, _) =>
        {
            var dlg = new ListEditDialog(L("Sign-Tools"), L("Name und Befehl je Sign-Tool. $f steht für die Datei, $q für ein Anführungszeichen."), L("Name"), "Befehl",
                _s.SignTools.Select(t => (t.Name, t.Command)).ToList(), null) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            _s.SignTools = dlg.Rows.Where(r => r.A.Trim().Length > 0).Select(r => new SignToolDef(r.A.Trim(), r.B)).ToList();
            Fill();
        };
        p.Add(b);
        return p.Root;
    }

    private FrameworkElement AssociationPage()
    {
        var p = new Page("Dateizuordnung", "Verknüpft .iss-Dateien für den aktuellen Benutzer mit diesem Programm. Administratorrechte sind nicht nötig.");
        var status = new TextBlock { Margin = new Thickness(0, 0, 0, 10) };
        void Upd() => status.Text = FileAssociation.IsRegistered() ? L("Zurzeit öffnet Doppelklick auf .iss-Dateien dieses Programm.") : L("Zurzeit ist dieses Programm nicht mit .iss-Dateien verknüpft.");
        Upd();
        p.Add(status);
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var reg = new Button { Content = L(".iss-Dateien verknüpfen"), Margin = new Thickness(0, 0, 8, 0) };
        reg.Click += (_, _) => { FileAssociation.Register(); Upd(); };
        var unreg = new Button { Content = L("Verknüpfung entfernen") };
        unreg.Click += (_, _) => { FileAssociation.Unregister(); Upd(); };
        sp.Children.Add(reg); sp.Children.Add(unreg);
        p.Add(sp);
        return p.Root;
    }

    private void Accept()
    {
        AppState.Settings = _s;
        AppState.DetectInstallation();
        DialogResult = true;
    }
}

/// <summary>.iss-Zuordnung unter HKCU\Software\Classes.</summary>
public static class FileAssociation
{
    private const string ProgId = "ScriptWorkbench.iss";

    public static bool IsRegistered()
    {
        using var k = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ProgId}\shell\open\command");
        return (k?.GetValue("") as string)?.Contains(Environment.ProcessPath ?? "\u0000", StringComparison.OrdinalIgnoreCase) == true;
    }

    public static void Register()
    {
        var exe = Environment.ProcessPath!;
        using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
            k.SetValue("", L("Inno-Setup-Skript"));
        using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}\DefaultIcon"))
            k.SetValue("", $"\"{exe}\",0");
        using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}\shell\open\command"))
            k.SetValue("", $"\"{exe}\" \"%1\"");
        using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}\shell\compile"))
            k.SetValue("", "Mit Script Workbench kompilieren");
        using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}\shell\compile\command"))
            k.SetValue("", $"\"{exe}\" -compile \"%1\"");
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.iss\OpenWithProgids"))
            k.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.iss"))
            k.SetValue("", ProgId);
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    public static void Unregister()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{ProgId}", false); } catch { }
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.iss", true);
            if (k?.GetValue("") as string == ProgId) k.DeleteValue("", false);
            using var o = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.iss\OpenWithProgids", true);
            o?.DeleteValue(ProgId, false);
        }
        catch { }
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    [System.Runtime.InteropServices.DllImport("shell32")]
    private static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
}
