using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AvalonDock;
using AvalonDock.Layout;
using ScriptWorkbench.Core.Compiler;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Core.Settings;
using ScriptWorkbench.Dialogs;
using ScriptWorkbench.Documents;
using ScriptWorkbench.Infrastructure;
using ScriptWorkbench.Views;

namespace ScriptWorkbench;

public sealed class OutputItem
{
    public required MessageLevel Level { get; init; }
    public required string Time { get; init; }
    public required string Text { get; init; }
    public string? File { get; init; }
    public int Line { get; init; }
    public string Glyph => Level switch
    {
        MessageLevel.Error => Glyphs.Error, MessageLevel.Warning => Glyphs.Warning, MessageLevel.Success => Glyphs.Success,
        MessageLevel.Debug => Glyphs.Debug, _ => Glyphs.Info,
    };
    public Brush GlyphBrush => Level switch
    {
        MessageLevel.Error => (Brush)Application.Current.FindResource("ErrorBrush"),
        MessageLevel.Warning or MessageLevel.Success => (Brush)Application.Current.FindResource("AmberBrush"),
        _ => (Brush)Application.Current.FindResource("SlateBrush"),
    };
}

public partial class MainWindow : Window
{
    private static AppSettings S => AppState.Settings;
    private readonly ObservableCollection<OutputItem> _compilerOut = new();
    private readonly ObservableCollection<OutputItem> _debugOut = new();
    private readonly DispatcherTimer _treeTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private ScriptDocument? _active;

    public MainWindow()
    {
        InitializeComponent();
        SetupOutputList(CompilerOut, _compilerOut);
        SetupOutputList(DebugOut, _debugOut);
        BuildCommands();
        SetupOptionsView.ConfigureSignTools = ConfigureSignTools;
        ScriptDocument.ModalViewHandler = (doc, key) =>
        {
            Dialogs.SetupOptionsWindow.Show(this, doc, key);
            // Baum wieder auf die aktuelle Ansicht stellen, damit ein erneuter Klick den Dialog wieder öffnet
            Dispatcher.BeginInvoke(() => SelectSectionNode(doc.CurrentView));
            return true;
        };
        BuildMenu();
        BuildToolbars();
        BuildSectionsTree();
        ApplyPaneTitles();
        Loc.Changed += ApplyLanguage;
        Closed += (_, _) => Loc.Changed -= ApplyLanguage;
        ApplyWindowSettings();
        _treeTimer.Tick += (_, _) => { _treeTimer.Stop(); RebuildStructure(); UpdateSectionsTree(); UpdateProjectTree(); };
        StructureTree.SelectedItemChanged += (_, e) => { if (e.NewValue is TreeViewItem { Tag: int line } && _active != null && StructureTree.IsKeyboardFocusWithin) _active.ShowLine(line, false); };
        StructureTree.MouseLeftButtonUp += (_, _) => { if (StructureTree.SelectedItem is TreeViewItem { Tag: int line }) _active?.ShowLine(line, false); };
        ProjectTree.MouseDoubleClick += (_, _) =>
        {
            if (ProjectTree.SelectedItem is TreeViewItem { Tag: string path } && File.Exists(path)) OpenFiles([path]);
            else if (ProjectTree.SelectedItem is TreeViewItem { Tag: ScriptDocument d }) Activate(d);
        };
        Drop += OnFileDrop;
        Closing += OnClosing;
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
        Activated += (_, _) => UpdateTitle();
    }

    // --- Start
    public void Startup(string[] files)
    {
        RestoreLayout();
        if (AppState.Installation == null)
            Log(_compilerOut, MessageLevel.Warning, L("Inno Setup wurde nicht gefunden. Bitte unter Werkzeuge ▸ Optionen ▸ Compiler das Verzeichnis angeben."));
        else
            Log(_compilerOut, MessageLevel.Info, LF("Inno Setup {0} gefunden: {1}", AppState.Installation.Version, AppState.Installation.Directory));
        if (files.Length > 0) { OpenFiles(files); return; }
        switch (S.Startup)
        {
            case StartupAction.OpenLastScript when S.RecentFiles.FirstOrDefault(File.Exists) is { } last:
                OpenFiles([last]); break;
            case StartupAction.ShowNewProjectDialog when S.ShowNewProjectDialog:
                Dispatcher.BeginInvoke(NewProject, DispatcherPriority.ApplicationIdle); break;
            default:
                NewScript(); break;
        }
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false;
        Focus();
    }

    private void ApplyWindowSettings()
    {
        if (!double.IsNaN(S.WindowLeft) && !double.IsNaN(S.WindowTop) && S.WindowLeft > SystemParameters.VirtualScreenLeft - 50 &&
            S.WindowTop > SystemParameters.VirtualScreenTop - 50 && S.WindowLeft < SystemParameters.VirtualScreenWidth - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = S.WindowLeft; Top = S.WindowTop;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = Math.Max(700, S.WindowWidth); Height = Math.Max(500, S.WindowHeight);
        if (S.WindowMaximized) WindowState = WindowState.Maximized;
        Status.Visibility = S.ShowEditorStatus ? Visibility.Visible : Visibility.Collapsed;
        Application.Current.Resources["TabIconVisibility"] = S.TabIcons ? Visibility.Visible : Visibility.Collapsed;
    }

    private IEnumerable<(string Id, LayoutAnchorable Pane)> Panes =>
    [
        ("sections", PaneSections), ("structure", PaneStructure), ("compilerout", PaneCompilerOut), ("debugout", PaneDebugOut), ("project", PaneProject),
    ];

    /// <summary>Sichtbarkeit der Dock-Fenster wiederherstellen (Format: "id=1;id=0").</summary>
    private void RestoreLayout()
    {
        var state = (S.DockLayout ?? "sections=1;structure=1;compilerout=0;debugout=0;project=0")
            .Split(';', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).Where(x => x.Length == 2)
            .ToDictionary(x => x[0], x => x[1] == "1");
        foreach (var (id, pane) in Panes)
            if (state.TryGetValue(id, out var visible) && !visible) pane.Hide();
    }

    private LayoutDocumentPane? _docPaneRef;
    private LayoutDocumentPane DocPaneRef
    {
        get
        {
            if (_docPaneRef?.Root != null) return _docPaneRef;
            var p = Dock.Layout.Descendents().OfType<LayoutDocumentPane>().FirstOrDefault();
            if (p == null)
            {
                // AvalonDock räumt einen leeren Dokumentbereich weg; dann einen neuen in die Mitte setzen.
                p = new LayoutDocumentPane();
                var root = Dock.Layout.RootPanel;
                var mid = root.Children.OfType<LayoutPanel>().FirstOrDefault(x => x.Orientation == System.Windows.Controls.Orientation.Vertical);
                if (mid != null) mid.Children.Insert(0, p);
                else root.Children.Insert(Math.Min(1, root.Children.Count), p);
            }
            return _docPaneRef = p;
        }
        set => _docPaneRef = value;
    }

    private void SaveLayout() =>
        S.DockLayout = string.Join(";", Panes.Select(p => $"{p.Id}={(p.Pane.IsHidden ? 0 : 1)}"));

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_debug != null && _debug.IsRunning)
        {
            if (!Ui.Ask(L("Ein Debug-Lauf ist aktiv. Setup beenden und das Programm schließen?"))) { e.Cancel = true; return; }
            _debug.Terminate();
        }
        foreach (var d in Documents.ToList())
            if (!ConfirmClose(d)) { e.Cancel = true; return; }
        S.OpenFiles = Documents.Where(d => d.FilePath != null).Select(d => d.FilePath!).ToList();
        S.WindowMaximized = WindowState == WindowState.Maximized;
        var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        S.WindowLeft = b.Left; S.WindowTop = b.Top; S.WindowWidth = b.Width; S.WindowHeight = b.Height;
        SaveLayout();
        S.Save();
    }

    // --- Dokumente
    public IEnumerable<ScriptDocument> Documents =>
        Dock.Layout.Descendents().OfType<LayoutDocument>().Select(d => d.Content).OfType<ScriptDocument>();

    private LayoutDocument? LayoutOf(ScriptDocument d) =>
        Dock.Layout.Descendents().OfType<LayoutDocument>().FirstOrDefault(x => ReferenceEquals(x.Content, d));

    public ScriptDocument? Active => _active;

    private void AddDocument(ScriptDocument d)
    {
        var ld = new LayoutDocument { Content = d, Title = d.DisplayName, ToolTip = d.FilePath ?? d.UntitledName, ContentId = d.FilePath ?? d.UntitledName };
        d.StateChanged += () => { UpdateDocTitle(d); if (d == _active) UpdateStatus(); };
        d.ModelChanged += () => { if (d == _active) { _treeTimer.Stop(); _treeTimer.Start(); } };
        d.ViewChanged += _ => { if (d == _active) { SelectSectionNode(d.CurrentView); UpdateStatus(); } };
        d.Editor.CaretMoved += () => { if (d == _active) UpdateCaretStatus(); };
        d.Editor.TextArea.KeyUp += (_, _) => { if (d == _active) UpdateCaretStatus(); };
        d.Editor.IncludeRequested += inc => OpenInclude(d, inc);
        d.Editor.BreakpointsChanged += () => { };
        d.Editor.ContextMenu = BuildEditorContextMenu(d);
        DocPaneRef.Children.Add(ld);
        ld.IsActive = true;
        SetActive(d);
    }

    private void UpdateDocTitle(ScriptDocument d)
    {
        var ld = LayoutOf(d);
        if (ld == null) return;
        ld.Title = d.DisplayName + (d.IsDirty ? " *" : "");
        ld.ToolTip = d.FilePath ?? d.UntitledName;
        if (d == _active) UpdateTitle();
    }

    private void Activate(ScriptDocument d)
    {
        var ld = LayoutOf(d);
        if (ld != null) ld.IsActive = true;
    }

    private void Dock_ActiveContentChanged(object? sender, EventArgs e)
    {
        if (Dock.ActiveContent is ScriptDocument d) SetActive(d);
    }

    private void SetActive(ScriptDocument? d)
    {
        if (_active == d) return;
        _active = d;
        UpdateTitle();
        UpdateStatus();
        RebuildStructure();
        UpdateSectionsTree();
        UpdateProjectTree();
        if (d != null) SelectSectionNode(d.CurrentView);
        CommandManager.InvalidateRequerySuggested();
    }

    private void UpdateTitle()
    {
        var compiler = AppState.Installation is { } inst ? $" – Inno Setup {inst.Version}" : "";
        if (_active == null) { Title = L("Script Workbench") + compiler; return; }
        var name = S.FullPathInTitle ? (_active.FilePath ?? _active.UntitledName) : _active.DisplayName;
        Title = $"{name}{(_active.IsDirty ? " *" : "")} – Script Workbench{compiler}";
    }

    private void Dock_DocumentClosing(object? sender, DocumentClosingEventArgs e)
    {
        if (e.Document.Content is not ScriptDocument d) return;
        if (!ConfirmClose(d)) { e.Cancel = true; return; }
        CloseCleanup(d);
    }

    private void CloseCleanup(ScriptDocument d)
    {
        if (_debugDoc == d && _debug?.IsRunning == true) _debug.Terminate();
        d.Close();
        if (d.FilePath != null) S.AddRecent(d.FilePath);
        if (_active == d) Dispatcher.BeginInvoke(() => { if (Documents.All(x => x != _active)) SetActive(Documents.FirstOrDefault()); });
    }

    private bool ConfirmClose(ScriptDocument d)
    {
        if (!d.IsDirty) return true;
        Activate(d);
        var r = Ui.AskCancel(LF("Änderungen an „{0}“ speichern?", d.DisplayName));
        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) return Save(d);
        return true;
    }

    public void CloseDocument(ScriptDocument d)
    {
        if (!ConfirmClose(d)) return;
        CloseCleanup(d);
        LayoutOf(d)?.Close();
        if (!Documents.Any()) SetActive(null);
    }

    public void OpenFiles(IEnumerable<string> files)
    {
        foreach (var f in files)
        {
            var full = Path.GetFullPath(f);
            var existing = Documents.FirstOrDefault(d => string.Equals(d.FilePath, full, StringComparison.OrdinalIgnoreCase));
            if (existing != null) { Activate(existing); continue; }
            try
            {
                // Ein unverändertes leeres Skript ersetzen
                var blank = Documents.Count() == 1 && _active is { FilePath: null, IsDirty: false } a && a.Text.Length == 0 ? _active : null;
                var d = ScriptDocument.Open(full);
                AddDocument(d);
                if (blank != null) CloseDocument(blank);
                S.AddRecent(full);
                d.ShowView(S.StartupSection is { Length: > 0 } sv ? sv : "Script");
            }
            catch (Exception ex) { Ui.Error(LF("„{0}“ konnte nicht geöffnet werden:\n{1}", f, ex.Message)); }
        }
        RebuildRecentMenu();
    }

    private void OpenInclude(ScriptDocument from, string include)
    {
        var expanded = include;
        if (include.StartsWith("compiler:", StringComparison.OrdinalIgnoreCase) && AppState.Installation != null)
            expanded = Path.Combine(AppState.Installation.Directory, include[9..]);
        var path = Path.IsPathRooted(expanded) ? expanded : Path.Combine(from.Directory ?? Environment.CurrentDirectory, expanded);
        if (File.Exists(path)) OpenFiles([path]);
        else Ui.Warn(LF("Die Include-Datei wurde nicht gefunden:\n{0}", path));
    }

    public void NewScript(string text = "")
    {
        var d = ScriptDocument.New(text);
        AddDocument(d);
        d.ShowView("Script");
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        if (e.Handled || e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        var scripts = files.Where(f => Path.GetExtension(f).ToLowerInvariant() is ".iss" or ".isi" or ".ish").ToList();
        if (scripts.Count > 0) { OpenFiles(scripts); e.Handled = true; }
    }

    // --- Speichern
    public bool Save(ScriptDocument d)
    {
        if (d.FilePath == null) return SaveAs(d);
        try { d.Save(); S.AddRecent(d.FilePath!); UpdateDocTitle(d); return true; }
        catch (Exception ex) { Ui.Error(L("Speichern fehlgeschlagen:\n") + ex.Message); return false; }
    }

    public bool SaveAs(ScriptDocument d)
    {
        var path = Ui.PickSaveFile(Ui.ScriptFilter, d.FilePath != null ? Path.GetFileName(d.FilePath) : d.UntitledName, d.Directory);
        if (path == null) return false;
        try
        {
            d.Save(path);
            var ld = LayoutOf(d);
            if (ld != null) ld.ContentId = path;
            S.AddRecent(path);
            UpdateDocTitle(d);
            RebuildRecentMenu();
            return true;
        }
        catch (Exception ex) { Ui.Error(L("Speichern fehlgeschlagen:\n") + ex.Message); return false; }
    }

    // --- Statusleiste
    private void UpdateStatus()
    {
        UpdateCaretStatus();
        if (_active == null) { StModified.Text = ""; StReadOnly.Text = ""; StEncoding.Text = ""; return; }
        StModified.Text = _active.IsDirty ? L("Geändert") : "";
        StReadOnly.Text = _active.ReadOnly ? L("Nur Lesen") : "";
        var enc = _active.LoadedEncoding;
        StEncoding.Text = enc == null ? (S.SaveEncoding == Core.IO.SaveEncoding.Utf8 ? "UTF-8" : "Auto (ANSI/UTF-8)")
            : enc.CodePage == 65001 ? "UTF-8" : enc.CodePage == 1200 ? "UTF-16" : enc.WebName.ToUpperInvariant();
    }

    private void UpdateCaretStatus()
    {
        if (_active == null) { StPos.Text = ""; return; }
        var c = _active.Editor.TextArea.Caret;
        StPos.Text = LF("Z {0}, Sp {1}", c.Line, c.Column);
        StInsert.Text = _active.Editor.TextArea.OverstrikeMode ? L("Überschreiben") : L("Einfügen");
    }

    private void SetInfo(string text) => StInfo.Text = text;

    // --- Ausgabe
    private void SetupOutputList(ListView lv, ObservableCollection<OutputItem> items)
    {
        var gv = new GridView();
        var iconCol = new GridViewColumn { Header = "", Width = 28 };
        var f = new FrameworkElementFactory(typeof(TextBlock));
        f.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(OutputItem.Glyph)));
        f.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(OutputItem.GlyphBrush)));
        f.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"));
        iconCol.CellTemplate = new DataTemplate { VisualTree = f };
        gv.Columns.Add(iconCol);
        gv.Columns.Add(new GridViewColumn { Header = L("Zeit"), Width = 70, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(OutputItem.Time)) });
        gv.Columns.Add(new GridViewColumn { Header = L("Meldung"), Width = 1200, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(OutputItem.Text)) });
        lv.View = gv;
        lv.ItemsSource = items;
        lv.MouseDoubleClick += (_, _) => { if (lv.SelectedItem is OutputItem it) JumpTo(it); };
        var cm = new ContextMenu();
        var copy = new MenuItem { Header = L("Kopieren") };
        copy.Click += (_, _) => { try { Clipboard.SetText(string.Join("\r\n", lv.SelectedItems.OfType<OutputItem>().Select(i => $"{i.Time}\t{i.Text}"))); } catch { } };
        var clear = new MenuItem { Header = L("Leeren") };
        clear.Click += (_, _) => items.Clear();
        cm.Items.Add(copy); cm.Items.Add(clear);
        lv.ContextMenu = cm;
    }

    private void Log(ObservableCollection<OutputItem> target, MessageLevel level, string text, string? file = null, int line = 0)
    {
        target.Add(new OutputItem { Level = level, Time = DateTime.Now.ToString("HH:mm:ss"), Text = text, File = file, Line = line });
        var lv = target == _compilerOut ? CompilerOut : DebugOut;
        if (lv.Items.Count > 0) lv.ScrollIntoView(lv.Items[^1]);
    }

    private void JumpTo(OutputItem it)
    {
        if (it.Line <= 0) return;
        ScriptDocument? d = _active;
        if (it.File != null && (d?.FilePath == null || !it.File.Equals(d.FilePath, StringComparison.OrdinalIgnoreCase)))
        {
            if (File.Exists(it.File)) { OpenFiles([it.File]); d = Documents.FirstOrDefault(x => it.File.Equals(x.FilePath, StringComparison.OrdinalIgnoreCase)); }
        }
        if (d == null) return;
        Activate(d);
        d.ShowView("Script");
        d.Editor.SetErrorLine(it.Line - 1);
    }

    private void ShowPane(LayoutAnchorable a)
    {
        if (a.IsHidden) a.Show();
        a.IsActive = true;
    }

    // --- Sektionenbaum
    private readonly Dictionary<string, TreeViewItem> _sectionNodes = new(StringComparer.OrdinalIgnoreCase);

    private static TreeViewItem Node(string text, string glyph, object? tag)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Glyphs.Icon(glyph, 13));
        sp.Children.Add(new TextBlock { Text = text, Margin = new Thickness(5, 1, 4, 1), VerticalAlignment = VerticalAlignment.Center });
        return new TreeViewItem { Header = sp, Tag = tag, Padding = new Thickness(1, 1, 1, 1) };
    }

    private static string GlyphForSection(string s) => s.ToLowerInvariant() switch
    {
        "setup" => Glyphs.Setup, "files" => Glyphs.File, "dirs" => Glyphs.Folder, "icons" => Glyphs.Shortcut, "registry" => Glyphs.Registry,
        "languages" => Glyphs.Language, "messages" or "custommessages" => Glyphs.Messages, "code" => Glyphs.Code, "run" or "uninstallrun" => Glyphs.Run,
        "ini" => Glyphs.Ini, "precompile" or "postcompile" => Glyphs.Compile, _ => Glyphs.Package,
    };

    private void BuildSectionsTree()
    {
        SectionsTree.Items.Clear();
        _sectionNodes.Clear();
        var script = Node(L("Skript"), Glyphs.Script, "Script");
        SectionsTree.Items.Add(script);
        _sectionNodes["Script"] = script;
        foreach (var s in SectionColumns.TreeOrder)
        {
            var n = Node(SectionColumns.Title(s), GlyphForSection(s), s);
            if (s == "Setup")
                foreach (var (id, title) in SetupOptionsView.Categories)
                {
                    var c = Node(L(title), Glyphs.Properties, "Setup:" + id);
                    n.Items.Add(c);
                    _sectionNodes["Setup:" + id] = c;
                }
            SectionsTree.Items.Add(n);
            _sectionNodes[s] = n;
        }
        if (_sectionsTreeHooked) return;
        _sectionsTreeHooked = true;
        SectionsTree.SelectedItemChanged += (_, e) =>
        {
            if (_suppressTreeNav || e.NewValue is not TreeViewItem { Tag: string key }) return;
            _active?.ShowView(key);
        };
    }

    private bool _sectionsTreeHooked;

    /// <summary>Baut alle sprachabhängigen Teile des Hauptfensters neu auf (Umschalten im Betrieb).</summary>
    public void ApplyLanguage()
    {
        BuildMenu();
        BuildToolbars();
        _suppressTreeNav = true;
        try
        {
            BuildSectionsTree();
            UpdateSectionsTree();
            if (_active != null) SelectSectionNode(_active.CurrentView);
        }
        finally { _suppressTreeNav = false; }
        ApplyPaneTitles();
        foreach (var d in Documents) d.InvalidateViews();
        UpdateTitle();
        UpdateStatus();
        RebuildStructure();
        UpdateProjectTree();
    }

    private void ApplyPaneTitles()
    {
        PaneSections.Title = L("Sektionen");
        PaneStructure.Title = L("Struktur");
        PaneProject.Title = L("Projekt-Manager");
        PaneCompilerOut.Title = L("Compiler-Ausgabe");
        PaneDebugOut.Title = L("Debugger-Ausgabe");
        if (CompilerOut.View is GridView g1 && g1.Columns.Count >= 3) { g1.Columns[1].Header = L("Zeit"); g1.Columns[2].Header = L("Meldung"); }
        if (DebugOut.View is GridView g2 && g2.Columns.Count >= 3) { g2.Columns[1].Header = L("Zeit"); g2.Columns[2].Header = L("Meldung"); }
    }

    /// <summary>Wechselt die Sprache der Oberfläche sofort und speichert die Wahl.</summary>
    public void SwitchLanguage(string code)
    {
        S.UiLanguage = code;
        try { S.Save(); } catch { }
        Loc.Set(Loc.Resolve(code));
    }

    private bool _suppressTreeNav;

    private void SelectSectionNode(string key)
    {
        if (!_sectionNodes.TryGetValue(key, out var n)) return;
        _suppressTreeNav = true;
        try { n.IsSelected = true; } finally { _suppressTreeNav = false; }
    }

    private void UpdateSectionsTree()
    {
        var present = _active?.Model.Sections.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
        foreach (var (key, node) in _sectionNodes)
        {
            if (key.Contains(':') || key == "Script") continue;
            if (node.Header is StackPanel sp && sp.Children[1] is TextBlock tb)
            {
                bool has = present.Contains(key);
                tb.FontWeight = has ? FontWeights.SemiBold : FontWeights.Normal;
                tb.Foreground = has ? (Brush)FindResource("InkBrush") : (Brush)FindResource("MutedTextBrush");
            }
        }
    }

    // --- Struktur
    private void RebuildStructure()
    {
        StructureTree.Items.Clear();
        if (_active == null) return;
        var m = _active.Model;
        foreach (var sec in m.Sections)
        {
            var n = Node($"[{sec.Name}]", GlyphForSection(sec.Name), sec.HeaderLine);
            if (sec.Name.Equals("Code", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var l in m.LinesOf(sec))
                {
                    var mm = Regex.Match(l.Text, @"^\s*(procedure|function)\s+([A-Za-z_][\w.]*)", RegexOptions.IgnoreCase);
                    if (mm.Success) n.Items.Add(Node(mm.Groups[2].Value, mm.Groups[1].Value.ToLowerInvariant() == "function" ? "" : "", l.Index));
                }
            }
            else
            {
                foreach (var l in m.LinesOf(sec))
                {
                    string? text = l.Kind switch
                    {
                        LineKind.Entry => FirstValue(l.Text),
                        LineKind.Directive => DirectiveLine.TryParse(l.Text, out var d) ? d.Key : null,
                        _ => null,
                    };
                    if (text != null) n.Items.Add(Node(text, "", l.Index));
                    if (n.Items.Count > 400) break;
                }
            }
            StructureTree.Items.Add(n);
        }
        var includes = m.Lines.Where(l => l.Kind == LineKind.Preprocessor && Regex.IsMatch(l.Text, @"^\s*#\s*include", RegexOptions.IgnoreCase)).ToList();
        if (includes.Count > 0)
        {
            var n = Node("Include-Dateien", Glyphs.File, includes[0].Index);
            foreach (var l in includes) n.Items.Add(Node(l.Text.Trim(), Glyphs.File, l.Index));
            StructureTree.Items.Add(n);
        }
    }

    private static string FirstValue(string line)
    {
        var e = Entry.Parse(line);
        var p = e.Params.FirstOrDefault();
        return p == null ? line.Trim() : p.Value;
    }

    private void UpdateProjectTree()
    {
        ProjectTree.Items.Clear();
        foreach (var d in Documents)
        {
            var n = Node(d.DisplayName, Glyphs.Script, d);
            foreach (var l in d.Model.Lines.Where(l => l.Kind == LineKind.Preprocessor))
            {
                var mm = Regex.Match(l.Text, @"^\s*#\s*include\s+[""<]([^"">]+)", RegexOptions.IgnoreCase);
                if (!mm.Success) continue;
                var p = mm.Groups[1].Value;
                var full = Path.IsPathRooted(p) ? p : Path.Combine(d.Directory ?? "", p);
                n.Items.Add(Node(p, Glyphs.File, full));
            }
            n.IsExpanded = true;
            ProjectTree.Items.Add(n);
        }
    }

    public void ShowSearchResults(string search, List<(int Line, string Text)> hits)
    {
        ShowPane(PaneCompilerOut);
        Log(_compilerOut, MessageLevel.Info, LF("Suche nach „{0}“: {1} Fundstelle(n)", search, hits.Count));
        foreach (var (line, text) in hits.Take(1000))
            Log(_compilerOut, MessageLevel.Info, "  " + LF("Zeile {0}: {1}", line, text), _active?.FilePath, line);
    }

    // --- Fensternachrichten (Debugger)
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_debug != null) return _debug.WndProc(msg, wParam, lParam, ref handled);
        return IntPtr.Zero;
    }
}
