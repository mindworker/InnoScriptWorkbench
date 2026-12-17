using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ScriptWorkbench.Core.Generators;
using ScriptWorkbench.Core.IO;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Dialogs;
using ScriptWorkbench.Documents;
using ScriptWorkbench.Infrastructure;
using ScriptWorkbench.Views;

namespace ScriptWorkbench;

public partial class MainWindow
{
    private readonly Dictionary<string, AppCommand> _cmds = new();
    private MenuItem _recentMenu = null!, _tabsMenu = null!, _sectionsMenu = null!;
    private readonly Dictionary<string, ToolBar> _toolbars = new();

    private AppCommand C(string id) => _cmds[id];
    public IReadOnlyCollection<AppCommand> AllCommands => _cmds.Values;

    /// <summary>Befehle ohne globale Tastenbindung: Editor und Eingabefelder behandeln sie selbst.</summary>
    private static readonly HashSet<string> DisplayOnly = ["Undo", "Redo", "Cut", "Copy", "Paste", "Delete", "SelectAll"];

    private bool HasDoc => _active != null;
    private bool InEditor => _active != null && _active.CurrentView == "Script";

    private void Add(string id, string text, string? glyph, string? gesture, Action exec, Func<bool>? can = null, Func<bool>? isChecked = null, bool showText = false)
        => _cmds[id] = new AppCommand(id, text, glyph, gesture, exec, can, null, showText) { IsChecked = isChecked };

    private void BuildCommands()
    {
        // Datei
        Add("NewProject", "Neues Setup-_Projekt …", Glyphs.Package, null, NewProject);
        Add("New", "_Neues Skript", Glyphs.New, "Ctrl+N", () => NewScript());
        Add("NewWizard", "Neues Skript mit _Assistent …", Glyphs.Wizard, "Ctrl+M", RunWizard);
        Add("Open", "Ö_ffnen …", Glyphs.Open, "Ctrl+O", OpenDialog);
        Add("Save", "_Speichern", Glyphs.Save, "Ctrl+S", () => { if (_active != null) Save(_active); }, () => HasDoc);
        Add("SaveAs", "Speichern _unter …", Glyphs.SaveAs, null, () => { if (_active != null) SaveAs(_active); }, () => HasDoc);
        Add("SaveAll", "_Alles speichern", Glyphs.SaveAll, "Ctrl+Shift+S", () => { foreach (var d in Documents.Where(d => d.IsDirty).ToList()) if (!Save(d)) break; }, () => Documents.Any(d => d.IsDirty));
        Add("EncAuto", "Auto (ANSI oder UTF-8)", null, null, () => { S.SaveEncoding = SaveEncoding.Auto; UpdateStatus(); }, isChecked: () => S.SaveEncoding == SaveEncoding.Auto);
        Add("EncUtf8", "UTF-8", null, null, () => { S.SaveEncoding = SaveEncoding.Utf8; UpdateStatus(); }, isChecked: () => S.SaveEncoding == SaveEncoding.Utf8);
        Add("Close", "Skript s_chließen", Glyphs.Close, "Ctrl+F4", () => { if (_active != null) CloseDocument(_active); }, () => HasDoc);
        Add("CloseAll", "A_lle schließen", null, "Ctrl+Shift+F4", () => { foreach (var d in Documents.ToList()) CloseDocument(d); }, () => HasDoc);
        Add("Exit", "_Beenden", null, null, Close);

        // Bearbeiten
        Add("Undo", "_Rückgängig", Glyphs.Undo, "Ctrl+Z", () => _active?.Editor.Undo(), () => _active?.Editor.CanUndo == true);
        Add("Redo", "_Wiederholen", Glyphs.Redo, "Ctrl+Y", () => _active?.Editor.Redo(), () => _active?.Editor.CanRedo == true);
        Add("Cut", "_Ausschneiden", Glyphs.Cut, "Ctrl+X", () => _active?.Editor.Cut(), () => InEditor);
        Add("Copy", "_Kopieren", Glyphs.Copy, "Ctrl+C", () => _active?.Editor.Copy(), () => InEditor);
        Add("Paste", "_Einfügen", Glyphs.Paste, "Ctrl+V", () => _active?.Editor.Paste(), () => InEditor);
        Add("Delete", "_Löschen", Glyphs.Delete, "Delete", () => _active?.Editor.Delete(), () => InEditor);
        Add("SelectAll", "Alles _markieren", Glyphs.SelectAll, "Ctrl+A", () => _active?.Editor.SelectAll(), () => InEditor);
        Add("ToggleComment", "Kommentar _umschalten", Glyphs.Comment, "Ctrl+Q", () => _active?.Editor.ToggleComment(), () => InEditor);

        // Suchen
        Add("Find", "_Suchen …", Glyphs.Find, "Ctrl+F", () => ShowFind(false), () => HasDoc);
        Add("FindNext", "_Weitersuchen", null, "F3", () => FindReplaceDialog.FindNext(this, true), () => HasDoc);
        Add("FindPrev", "_Rückwärts suchen", null, "Ctrl+F3", () => FindReplaceDialog.FindNext(this, false), () => HasDoc);
        Add("Replace", "_Ersetzen …", Glyphs.Replace, "Ctrl+H", () => ShowFind(true), () => HasDoc);
        Add("GotoLine", "_Gehe zu Zeile …", Glyphs.GoTo, "Ctrl+G", GotoLine, () => HasDoc);

        // Ansicht
        Add("ViewSections", "_Sektionen", null, "F11", () => TogglePane(PaneSections), isChecked: () => !PaneSections.IsHidden);
        Add("ViewStructure", "S_truktur", null, "F12", () => TogglePane(PaneStructure), isChecked: () => !PaneStructure.IsHidden);
        Add("ViewProject", "_Projekt-Manager", null, "Ctrl+Shift+F11", () => TogglePane(PaneProject), isChecked: () => !PaneProject.IsHidden);
        Add("ViewMessages", "_Meldungen", null, "Ctrl+Shift+F12", ToggleMessages, isChecked: () => !PaneCompilerOut.IsHidden || !PaneDebugOut.IsHidden);
        Add("ViewStatus", "Status_leiste", null, null, () =>
        {
            S.ShowEditorStatus = !S.ShowEditorStatus;
            Status.Visibility = S.ShowEditorStatus ? Visibility.Visible : Visibility.Collapsed;
        }, isChecked: () => Status.Visibility == Visibility.Visible);
        foreach (var (id, title) in new[] { ("Standard", "Standardleiste"), ("Edit", "Bearbeiten"), ("Project", "Projekt"), ("Debug", "Debug") })
            Add("Tb" + id, title, null, null, () => ToggleToolbar(id), isChecked: () => _toolbars.TryGetValue(id, out var t) && t.Visibility == Visibility.Visible);
        Add("TbLock", "Symbolleisten _fixieren", null, null, () => { S.LockToolbars = !S.LockToolbars; Tray.IsLocked = S.LockToolbars; }, isChecked: () => S.LockToolbars);
        Add("TbCustomize", "_Anpassen …", null, null, () => ShowOptions("Anzeige"));

        // Projekt
        Add("RelativePaths", "_Relative Pfade verwenden", null, null, () => S.UseRelativePaths = !S.UseRelativePaths, isChecked: () => S.UseRelativePaths);
        Add("LangOptions", "_Sprachoptionen …", Glyphs.Language, null, () => _active?.ShowView("LangOptions"), () => HasDoc);
        Add("Fonts", "Schriften _installieren …", Glyphs.Font, null, InstallFonts, () => HasDoc);
        Add("FileAssoc", "_Dateizuordnung anlegen …", Glyphs.Link, null, FileAssociation, () => HasDoc);
        Add("Bde", "_BDE-Alias anlegen …", Glyphs.Database, null, BdeAlias, () => HasDoc);
        Add("Odbc", "_ODBC-Profil anlegen …", Glyphs.Database, null, OdbcProfile, () => HasDoc);
        Add("InetShortcut", "_Internet-Verknüpfung anlegen …", Glyphs.Link, null, InternetShortcut, () => HasDoc);
        Add("UninstallIcon", "De_installations-Symbol anlegen", Glyphs.Shortcut, null, UninstallIcon, () => HasDoc);
        Add("ImportIni", "_INI-Datei …", null, null, () => ImportToSection("INI"), () => HasDoc);
        Add("ImportIsl", "_Messages-Datei …", null, null, () => ImportToSection("Messages"), () => HasDoc);
        Add("ImportReg", "_Registry-Datei (.reg) …", null, null, () => ImportToSection("Registry"), () => HasDoc);
        Add("ExportIni", "[INI] …", null, null, () => Export("INI"), () => HasDoc);
        Add("ExportMessages", "[Messages] …", null, null, () => Export("Messages"), () => HasDoc);
        Add("ExportRegistry", "[Registry] …", null, null, () => Export("Registry"), () => HasDoc);
        Add("Compile", "_Kompilieren", Glyphs.Compile, "Ctrl+F9", () => _ = CompileActiveAsync(), () => HasDoc && !_compiling, showText: true);
        Add("AbortCompile", "Kompilieren a_bbrechen", Glyphs.Stop, null, AbortCompile, () => _compiling);
        Add("LowPriority", "_Niedrige Priorität beim Kompilieren", null, null, () => S.LowPriorityCompile = !S.LowPriorityCompile, isChecked: () => S.LowPriorityCompile);
        Add("OpenOutput", "_Ausgabeordner öffnen", Glyphs.Folder, null, OpenOutputFolder, () => HasDoc);
        Add("OpenInInno", "In Inno Setup ö_ffnen", Glyphs.OpenExternal, "Ctrl+Shift+F9", OpenInInnoSetup, () => HasDoc);

        // Debug
        Add("Run", "_Ausführen", Glyphs.Run, "F9", () => _ = DebugRunAsync(Core.Debugging.StepMode.Run), () => HasDoc && !_compiling && (_debug == null || !_debug.IsRunning || _debug.IsPaused));
        Add("RunToCursor", "Ausführen bis _Cursor", Glyphs.RunToCursor, "F4", () => _ = DebugRunAsync(Core.Debugging.StepMode.RunToCursor), () => InEditor && !_compiling && (_debug == null || !_debug.IsRunning || _debug.IsPaused));
        Add("StepInto", "_Einzelschritt", Glyphs.StepInto, "F7", () => _ = DebugRunAsync(Core.Debugging.StepMode.StepInto), () => HasDoc && !_compiling && (_debug == null || !_debug.IsRunning || _debug.IsPaused));
        Add("StepOver", "_Gesamtschritt", Glyphs.StepOver, "F8", () => _ = DebugRunAsync(Core.Debugging.StepMode.StepOver), () => HasDoc && !_compiling && (_debug == null || !_debug.IsRunning || _debug.IsPaused));
        Add("StepOut", "_Bis Rücksprung", null, "Shift+F8", () => _ = DebugRunAsync(Core.Debugging.StepMode.StepOut), () => _debug is { IsPaused: true, PausedAtCodeLine: true });
        Add("Pause", "_Pause", Glyphs.Pause, null, () => { if (_debug?.Pause() == false) Ui.Info(L("Es steht bereits eine Pause an.")); }, () => _debug is { IsRunning: true, IsPaused: false });
        Add("Terminate", "B_eenden", Glyphs.Terminate, "Ctrl+F2", () => _debug?.Terminate(), () => _debug?.IsRunning == true);
        Add("Detach", "Debugger _trennen", Glyphs.Detach, "Ctrl+Shift+F2", () => _debug?.Detach(), () => _debug?.IsConnected == true);
        Add("TargetSetup", "_Setup", null, "Ctrl+W", () => SetTarget(Core.Debugging.DebugTarget.Setup), isChecked: () => _target == Core.Debugging.DebugTarget.Setup);
        Add("TargetUninstall", "_Deinstallation", null, "Ctrl+E", () => SetTarget(Core.Debugging.DebugTarget.Uninstall), isChecked: () => _target == Core.Debugging.DebugTarget.Uninstall);
        Add("DebugParams", "_Parameter …", Glyphs.Params, null, DebugParameters);
        Add("Evaluate", "_Konstante auswerten …", Glyphs.Evaluate, "Shift+F4", EvaluateConstant, () => _debug?.IsConnected == true);
        Add("ToggleBreakpoint", "_Haltepunkt umschalten", Glyphs.Breakpoint, "F5", () => { if (_active != null) _active.Editor.ToggleBreakpoint(_active.Editor.TextArea.Caret.Line - 1); }, () => InEditor);

        // Werkzeuge
        Add("Guid", "_GUID erzeugen", Glyphs.Guid, "Ctrl+Shift+G", InsertGuid, () => InEditor);
        Add("SignTools", "_Sign-Tools konfigurieren …", Glyphs.Sign, null, ConfigureSignTools);
        Add("Options", "_Optionen …", Glyphs.Options, null, () => ShowOptions(null));

        // Tabs
        Add("NextTab", "_Nächster Tab", null, "Ctrl+Tab", () => CycleTab(1), () => Documents.Count() > 1);
        Add("PrevTab", "_Vorheriger Tab", null, "Ctrl+Shift+Tab", () => CycleTab(-1), () => Documents.Count() > 1);

        // Hilfe
        Add("ProgramHelp", "_Programmhilfe", Glyphs.Help, "Shift+F1", () => new ProgramHelpWindow(_cmds.Values).Show());
        Add("InnoHelp", "_Inno-Setup-Dokumentation", null, "F1", ContextHelp);
        Add("Examples", "Inno-Setup-_Beispiele", null, null, () => OpenPath(AppState.Installation?.ExamplesDirectory));
        Add("Faq", "_FAQ", null, null, () => Ui.OpenUrl("https://jrsoftware.org/isfaq.php"));
        Add("WhatsNew", "_Versionshistorie", null, null, () =>
        {
            var local = AppState.Installation == null ? null : Path.Combine(AppState.Installation.Directory, "whatsnew.htm");
            if (local != null && File.Exists(local)) OpenPath(local); else Ui.OpenUrl("https://jrsoftware.org/isinfo.php");
        });
        Add("Website", "Inno-Setup-_Website", null, null, () => Ui.OpenUrl("https://jrsoftware.org/isinfo.php"));
        Add("IsppHelp", "IS_PP-Dokumentation", null, "Shift+F2", () => HelpService.ShowTopic("topic_isppoverview.htm"));
        Add("PascalWeb", "Pascal-_Script-Website", null, null, () => Ui.OpenUrl("https://www.remobjects.com/ps.aspx"));
        Add("Donate", "Inno Setup _unterstützen", null, null, () => Ui.OpenUrl("https://jrsoftware.org/isdonate.php"));
        Add("AboutInno", "Über Inno _Setup", null, null, AboutInnoSetup);
        Add("About", "Ü_ber Script Workbench", null, null, () => new AboutWindow().ShowDialog());

        // Gespeicherte Kürzel anwenden
        foreach (var (id, g) in S.Shortcuts) if (_cmds.TryGetValue(id, out var c)) c.Gesture = g;
        ApplyKeyBindings();
    }

    public void ApplyKeyBindings()
    {
        InputBindings.Clear();
        foreach (var c in _cmds.Values)
        {
            if (DisplayOnly.Contains(c.Id) || c.ParseGesture() is not { } g) continue;
            InputBindings.Add(new KeyBinding(c, g));
        }
    }

    // --- Menü
    private MenuItem Mi(string id)
    {
        var c = C(id);
        var mi = new MenuItem { Header = c.Text, Command = c, InputGestureText = c.GestureText };
        if (c.Glyph != null) mi.Icon = Glyphs.Icon(c.Glyph, 15);
        if (c.IsChecked != null)
        {
            mi.IsCheckable = false;
            mi.Loaded += (_, _) => mi.IsChecked = c.IsChecked();
        }
        return mi;
    }

    private static MenuItem Sub(string header, params object[] items)
    {
        var m = new MenuItem { Header = header };
        foreach (var i in items) m.Items.Add(i);
        return m;
    }

    private static Separator Sep() => new();

    private void BuildMenu()
    {
        MainMenu.Items.Clear();
        _recentMenu = new MenuItem { Header = L("_Zuletzt geöffnete Skripte") };
        RebuildRecentMenu();
        var enc = Sub(L("_Kodierung beim Speichern"), Mi("EncAuto"), Mi("EncUtf8"));
        MainMenu.Items.Add(Sub(L("_Datei"),
            Sub(L("Ne_u"), Mi("NewProject"), Mi("New"), Mi("NewWizard")),
            Mi("Open"), Sep(), Mi("Save"), Mi("SaveAs"), Mi("SaveAll"), enc, Sep(), Mi("Close"), Mi("CloseAll"), Sep(), _recentMenu, Sep(), Mi("Exit")));

        MainMenu.Items.Add(Sub(L("_Bearbeiten"), Mi("Undo"), Mi("Redo"), Sep(), Mi("Cut"), Mi("Copy"), Mi("Paste"), Mi("Delete"), Sep(), Mi("SelectAll"), Sep(), Mi("ToggleComment")));

        var setBm = new MenuItem { Header = L("Lesezeichen _setzen/entfernen") };
        var goBm = new MenuItem { Header = L("Gehe zu _Lesezeichen") };
        for (int i = 0; i <= 9; i++)
        {
            int d = i;
            var a = new MenuItem { Header = LF("Lesezeichen _{0}", i), InputGestureText = AppCommand.DisplayGesture($"Ctrl+Shift+{i}") };
            a.Click += (_, _) => _active?.Editor.ToggleBookmark(d);
            setBm.Items.Add(a);
            var b = new MenuItem { Header = LF("Lesezeichen _{0}", i), InputGestureText = AppCommand.DisplayGesture($"Ctrl+{i}") };
            b.Click += (_, _) => _active?.Editor.GotoBookmark(d);
            goBm.Items.Add(b);
        }
        MainMenu.Items.Add(Sub(L("_Suchen"), Mi("Find"), Mi("FindNext"), Mi("FindPrev"), Mi("Replace"), Sep(), Mi("GotoLine"), Sep(), setBm, goBm));

        _sectionsMenu = new MenuItem { Header = L("_Gehe zu Sektion") };
        _sectionsMenu.SubmenuOpened += (_, e) =>
        {
            if (e.OriginalSource != _sectionsMenu) return;
            _sectionsMenu.Items.Clear();
            var mi = new MenuItem { Header = L("Skript") }; mi.Click += (_, _) => _active?.ShowView("Script"); _sectionsMenu.Items.Add(mi);
            foreach (var s in SectionColumns.TreeOrder)
            {
                var it = new MenuItem { Header = $"[{s}]  {SectionColumns.Title(s)}", IsEnabled = HasDoc };
                var key = s; it.Click += (_, _) => _active?.ShowView(key);
                _sectionsMenu.Items.Add(it);
            }
        };
        _sectionsMenu.Items.Add(new MenuItem());
        MainMenu.Items.Add(Sub(L("_Ansicht"), Mi("ViewSections"), Mi("ViewStructure"), Mi("ViewProject"), Mi("ViewMessages"), Mi("ViewStatus"), Sep(),
            Sub(L("Symbolleisten"), Mi("TbStandard"), Mi("TbEdit"), Mi("TbProject"), Mi("TbDebug"), Sep(), Mi("TbLock"), Mi("TbCustomize")), _sectionsMenu));

        var setupOpts = new MenuItem { Header = L("Setup-_Optionen") };
        foreach (var (id, title) in SetupOptionsView.Categories)
        {
            var it = new MenuItem { Header = L(title) };
            var key = "Setup:" + id;
            it.Click += (_, _) => _active?.ShowView(key);
            setupOpts.Items.Add(it);
        }
        MainMenu.Items.Add(Sub(L("_Projekt"), setupOpts, Mi("RelativePaths"), Sep(), Mi("LangOptions"), Mi("Fonts"), Mi("FileAssoc"), Mi("Bde"), Mi("Odbc"),
            Mi("InetShortcut"), Mi("UninstallIcon"), Sep(),
            Sub(L("_Import aus Datei"), Mi("ImportIni"), Mi("ImportIsl"), Mi("ImportReg")),
            Sub(L("_Export in Datei"), Mi("ExportIni"), Mi("ExportMessages"), Mi("ExportRegistry")), Sep(),
            Mi("Compile"), Mi("AbortCompile"), Mi("LowPriority"), Sep(), Mi("OpenOutput"), Mi("OpenInInno")));

        MainMenu.Items.Add(Sub(L("De_bug"), Mi("Run"), Mi("RunToCursor"), Mi("StepInto"), Mi("StepOver"), Mi("StepOut"), Sep(), Mi("Pause"), Mi("Terminate"), Mi("Detach"), Sep(),
            Sub(L("_Ziel"), Mi("TargetSetup"), Mi("TargetUninstall")), Mi("DebugParams"), Sep(), Mi("Evaluate"), Mi("ToggleBreakpoint")));

        var langMenu = new MenuItem { Header = L("_Sprache") };
        langMenu.Icon = Glyphs.Icon(Glyphs.Language, 15);
        foreach (var (code, name) in Loc.Available())
        {
            var it = new MenuItem { Header = name.Replace("_", "__"), IsChecked = code.Equals(Loc.Current, StringComparison.OrdinalIgnoreCase) };
            var c = code; it.Click += (_, _) => SwitchLanguage(c);
            langMenu.Items.Add(it);
        }
        langMenu.Items.Add(Sep());
        var langFolder = new MenuItem { Header = L("Sprachdateien-Ordner öffnen") };
        langFolder.Click += (_, _) =>
        {
            var dir = Loc.Folders.Last();
            Directory.CreateDirectory(dir);
            OpenPath(dir);
        };
        langMenu.Items.Add(langFolder);
        MainMenu.Items.Add(Sub(L("_Werkzeuge"), Mi("Guid"), Sep(), Mi("SignTools"), Mi("Options"), langMenu));

        _tabsMenu = new MenuItem { Header = L("_Tabs") };
        _tabsMenu.SubmenuOpened += (_, e) =>
        {
            if (e.OriginalSource != _tabsMenu) return;
            _tabsMenu.Items.Clear();
            foreach (var d in Documents)
            {
                var it = new MenuItem { Header = d.DisplayName + (d.IsDirty ? " *" : ""), IsChecked = d == _active, ToolTip = d.FilePath };
                var doc = d; it.Click += (_, _) => Activate(doc);
                _tabsMenu.Items.Add(it);
            }
            if (_tabsMenu.Items.Count > 0) _tabsMenu.Items.Add(Sep());
            _tabsMenu.Items.Add(Mi("NextTab")); _tabsMenu.Items.Add(Mi("PrevTab"));
        };
        _tabsMenu.Items.Add(new MenuItem());
        MainMenu.Items.Add(_tabsMenu);

        MainMenu.Items.Add(Sub(L("_Hilfe"), Mi("ProgramHelp"), Mi("InnoHelp"), Mi("Examples"), Mi("Faq"), Mi("WhatsNew"), Mi("Website"), Sep(),
            Mi("IsppHelp"), Mi("PascalWeb"), Sep(), Mi("Donate"), Mi("AboutInno"), Mi("About")));
    }

    private void RebuildRecentMenu()
    {
        if (_recentMenu == null) return;
        _recentMenu.Items.Clear();
        int n = 1;
        foreach (var f in S.RecentFiles.Take(12))
        {
            var path = f;
            var mi = new MenuItem { Header = $"_{n++ % 10} {f.Replace("_", "__")}", IsEnabled = File.Exists(f) };
            mi.Click += (_, _) => OpenFiles([path]);
            _recentMenu.Items.Add(mi);
        }
        if (_recentMenu.Items.Count == 0) _recentMenu.Items.Add(new MenuItem { Header = L("(keine)"), IsEnabled = false });
        else
        {
            _recentMenu.Items.Add(Sep());
            var clear = new MenuItem { Header = L("Liste leeren") };
            clear.Click += (_, _) => { S.RecentFiles.Clear(); RebuildRecentMenu(); };
            _recentMenu.Items.Add(clear);
        }
    }

    // --- Symbolleisten
    public void BuildToolbars()
    {
        Tray.ToolBars.Clear();
        _toolbars.Clear();
        Tray.IsLocked = S.LockToolbars;
        ToolBar Bar(string id, int band, params object[] items)
        {
            var tb = new ToolBar { Band = band, Background = System.Windows.Media.Brushes.Transparent };
            foreach (var i in items) tb.Items.Add(i is string s ? (s == "|" ? new Separator() : ToolButton(s)) : i);
            Tray.ToolBars.Add(tb);
            _toolbars[id] = tb;
            return tb;
        }
        Bar("Standard", 0, "New", "Open", "|", "Save", "SaveAs", "SaveAll", "|", "Close");
        Bar("Edit", 0, "Undo", "Redo", "|", "Cut", "Copy", "Paste", "|", "Find", BookmarkDrop(true), BookmarkDrop(false));
        var setupSplit = DropButton(Glyphs.Setup, L("Setup-Optionen"), () =>
            SetupOptionsView.Categories.Select(c => (L(c.Title), (Action)(() => _active?.ShowView("Setup:" + c.Id)))).ToList(),
            () => _active?.ShowView("Setup"));
        var sectionsDrop = DropButton(Glyphs.Sections, L("Sektionen"), () =>
            new[] { (L("Skript"), (Action)(() => _active?.ShowView("Script"))) }
                .Concat(SectionColumns.TreeOrder.Select(s => ($"[{s}]  {SectionColumns.Title(s)}", (Action)(() => _active?.ShowView(s))))).ToList(), null);
        Bar("Project", 1, setupSplit, sectionsDrop, "|", "Compile", "AbortCompile", "|", "OpenInInno");
        var target = DropButton(Glyphs.Target, TargetText(), () =>
        [
            ("Setup", () => SetTarget(Core.Debugging.DebugTarget.Setup)),
            (L("Deinstallation"), () => SetTarget(Core.Debugging.DebugTarget.Uninstall)),
        ], null);
        _targetButton = target;
        Bar("Debug", 1, "Run", "|", "RunToCursor", "StepInto", "StepOver", "|", "Pause", "Terminate", "|", "Detach", target, "|", "DebugParams", "Evaluate", "ToggleBreakpoint");
    }

    private Button? _targetButton;
    private string TargetText() => L("Ziel") + (_target == Core.Debugging.DebugTarget.Setup ? " – [Setup]" : " – [" + L("Deinstallation") + "]");

    private object ToolButton(string id)
    {
        var c = C(id);
        var b = new Button { Command = c, ToolTip = c.PlainText + (c.Gesture != null ? $" ({c.GestureText})" : ""), Padding = new Thickness(3, 2, 3, 2), MinWidth = 0, MinHeight = 0 };
        System.Windows.Automation.AutomationProperties.SetName(b, c.PlainText.TrimEnd(' ', '.', '…'));
        b.Content = ButtonContent(c.Glyph, c.PlainText, c.ShowTextInToolbar);
        b.Style = (Style)FindResource(ToolBar.ButtonStyleKey);
        return b;
    }

    private object ButtonContent(string? glyph, string text, bool selectiveText)
    {
        var mode = S.ToolbarTextMode;
        bool showText = mode == "IconsText" || mode == "TextOnly" || (mode == "IconsSelectiveText" && selectiveText);
        bool showIcon = mode != "TextOnly" && glyph != null;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        if (showIcon) sp.Children.Add(Glyphs.Icon(glyph!, S.ToolbarIconSize));
        if (showText || !showIcon) sp.Children.Add(new TextBlock { Text = text, Margin = new Thickness(showIcon ? 5 : 2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }

    private Button DropButton(string glyph, string text, Func<List<(string, Action)>> items, Action? click)
    {
        var sp = (StackPanel)ButtonContent(glyph, text, true);
        sp.Children.Add(new TextBlock { Text = "", FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 8, Margin = new Thickness(4, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Content = sp, ToolTip = text, Padding = new Thickness(3, 2, 3, 2) };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Style = (Style)FindResource(ToolBar.ButtonStyleKey);
        b.Click += (_, e) =>
        {
            var cm = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom };
            if (click != null)
            {
                var all = new MenuItem { Header = text, FontWeight = FontWeights.SemiBold };
                all.Click += (_, _) => click();
                cm.Items.Add(all); cm.Items.Add(new Separator());
            }
            foreach (var (h, a) in items())
            {
                var mi = new MenuItem { Header = h, IsEnabled = HasDoc };
                var act = a; mi.Click += (_, _) => act();
                cm.Items.Add(mi);
            }
            cm.IsOpen = true;
        };
        return b;
    }

    private Button BookmarkDrop(bool set)
    {
        return DropButton(set ? Glyphs.Bookmark : Glyphs.GoTo, set ? L("Lesezeichen setzen") : L("Gehe zu Lesezeichen"),
            () => Enumerable.Range(0, 10).Select(i => (LF("Lesezeichen {0}", i), (Action)(() =>
            {
                if (set) _active?.Editor.ToggleBookmark(i); else _active?.Editor.GotoBookmark(i);
            }))).ToList(), null);
    }

    private void ToggleToolbar(string id)
    {
        if (!_toolbars.TryGetValue(id, out var t)) return;
        t.Visibility = t.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }

    private void TogglePane(AvalonDock.Layout.LayoutAnchorable a)
    {
        if (a.IsHidden) a.Show(); else a.Hide();
    }

    private void ToggleMessages()
    {
        if (PaneCompilerOut.IsHidden || PaneDebugOut.IsHidden) { PaneCompilerOut.Show(); PaneDebugOut.Show(); PaneCompilerOut.IsActive = true; }
        else { PaneCompilerOut.Hide(); PaneDebugOut.Hide(); }
    }

    private ContextMenu BuildEditorContextMenu(ScriptDocument d)
    {
        var cm = new ContextMenu();
        cm.Items.Add(Mi("Undo")); cm.Items.Add(Mi("Redo")); cm.Items.Add(Sep());
        cm.Items.Add(Mi("Cut")); cm.Items.Add(Mi("Copy")); cm.Items.Add(Mi("Paste")); cm.Items.Add(Mi("Delete")); cm.Items.Add(Sep());
        cm.Items.Add(Mi("SelectAll")); cm.Items.Add(Mi("ToggleComment")); cm.Items.Add(Sep());
        var inc = new MenuItem { Header = L("Include-Datei öffnen") };
        inc.Click += (_, _) => { if (d.Editor.IncludeAtLine(d.Editor.TextArea.Caret.Line) is { } p) OpenInclude(d, p); };
        cm.Items.Add(inc);
        var conv = new MenuItem { Header = L("Überholte Direktive umwandeln") };
        conv.Click += (_, _) => ConvertObsolete(d);
        cm.Items.Add(conv);
        cm.Items.Add(Mi("ToggleBreakpoint"));
        cm.Items.Add(Mi("InnoHelp"));
        cm.Opened += (_, _) =>
        {
            inc.IsEnabled = d.Editor.IncludeAtLine(d.Editor.TextArea.Caret.Line) != null;
            conv.IsEnabled = ObsoleteAtCaret(d) != null;
        };
        return cm;
    }

    // --- Befehlsimplementierungen
    private void OpenDialog()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = Ui.ScriptFilter, Multiselect = true, InitialDirectory = _active?.Directory ?? "" };
        if (dlg.ShowDialog(this) == true) OpenFiles(dlg.FileNames);
    }

    private void NewProject()
    {
        var dlg = new NewProjectDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        switch (dlg.Choice)
        {
            case NewProjectChoice.Empty: NewScript(); break;
            case NewProjectChoice.Simple when dlg.UseWizard: RunWizard(); break;
            case NewProjectChoice.Simple: NewScript(WizardScriptGenerator.Generate(new WizardData())); break;
            case NewProjectChoice.Recent when dlg.TemplatePath != null:
                OpenFiles([dlg.TemplatePath]); break;
            case NewProjectChoice.Template when dlg.TemplatePath != null:
                NewScript(ScriptFile.Load(dlg.TemplatePath).Text); break;
        }
    }

    private void RunWizard()
    {
        var w = new WizardWindow(null) { Owner = this };
        if (w.ShowDialog() != true || w.Result == null) return;
        NewScript(WizardScriptGenerator.Generate(w.Result));
        if (w.CompileNow)
        {
            if (_active != null && SaveAs(_active)) _ = CompileActiveAsync();
        }
    }

    private void ShowFind(bool replace)
    {
        if (_active == null) return;
        _active.ShowView("Script");
        FindReplaceDialog.Show(this, replace);
    }

    private void GotoLine()
    {
        if (_active == null) return;
        _active.ShowView("Script");
        int max = _active.Editor.Document.LineCount;
        var f = new FormDialog(L("Gehe zu Zeile"), LF("Zeilennummer zwischen 1 und {0}.", max), 360);
        var n = f.AddInt(L("Zeile"), _active.Editor.TextArea.Caret.Line, 1, max, required: true);
        if (!f.ShowDialog()) return;
        _active.Editor.GotoLine(int.Parse(n.Value), false);
    }

    private void CycleTab(int dir)
    {
        var docs = Documents.ToList();
        if (docs.Count < 2 || _active == null) return;
        int i = docs.IndexOf(_active);
        Activate(docs[(i + dir + docs.Count) % docs.Count]);
    }

    private void InsertGuid()
    {
        if (_active == null) return;
        var g = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
        var ed = _active.Editor;
        if (ed.SelectionLength > 0 && !Ui.Ask(L("Die Auswahl durch eine neue GUID ersetzen?"))) return;
        ed.Document.Replace(ed.SelectionStart, ed.SelectionLength, g);
    }

    private void ContextHelp()
    {
        if (_active == null || _active.CurrentView != "Script") { HelpService.ShowTopic(_active != null ? HelpService.TopicFor(_active.CurrentView.Split(':')[0], null) : null); return; }
        var ed = _active.Editor;
        HelpService.ShowTopic(HelpService.TopicFor(ed.WordAtCaret(), ed.SectionAtCaret()));
    }

    private static void OpenPath(string? p)
    {
        if (p == null || !(File.Exists(p) || Directory.Exists(p))) { Ui.Warn(L("Nicht gefunden: ") + p); return; }
        Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
    }

    private void AboutInnoSetup()
    {
        var inst = AppState.Installation;
        if (inst == null) { Ui.Warn(L("Inno Setup wurde nicht gefunden.")); return; }
        string ver = inst.Version;
        try { using var dll = new Core.Compiler.DllCompiler(inst); ver = dll.VersionText; } catch { }
        Ui.Info(LF("Inno Setup {0}\n\nVerzeichnis: {1}\n\nInno Setup ist ein kostenloser Installer für Windows-Programme von Jordan Russell und Martijn Laan.\nhttps://jrsoftware.org", ver, inst.Directory), L("Über Inno Setup"));
    }

    private void OpenOutputFolder()
    {
        if (_active == null) return;
        var m = _active.Model;
        var outDir = m.GetDirective("Setup", "OutputDir") ?? "Output";
        var src = _active.SourceDirectory ?? _active.Directory;
        if (src == null) { Ui.Info(L("Das Skript ist noch nicht gespeichert.")); return; }
        var full = PathUtil.MakeAbsolute(outDir, src);
        if (!Directory.Exists(full)) { Ui.Info(LF("Der Ausgabeordner existiert noch nicht:\n{0}", full)); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{full}\"") { UseShellExecute = true });
    }

    private void OpenInInnoSetup()
    {
        if (_active == null) return;
        var ide = AppState.Installation?.IdePath;
        if (ide == null) { Ui.Warn(L("Die Inno-Setup-IDE wurde nicht gefunden.")); return; }
        if (_active.FilePath == null || _active.IsDirty)
        {
            if (!Ui.Ask(L("Das Skript muss dazu gespeichert werden. Jetzt speichern?")) || !Save(_active)) return;
        }
        Process.Start(new ProcessStartInfo(ide, $"\"{_active.FilePath}\"") { UseShellExecute = true });
    }

    // --- Hilfsdialoge
    private void AppendBlocks(IEnumerable<SectionLines> blocks)
    {
        if (_active == null) return;
        var ed = _active.BeginEdit();
        foreach (var b in blocks)
        {
            if (b.Section == "Setup")
                foreach (var l in b.Lines) { DirectiveLine.TryParse(l, out var dl); ed.SetDirective("Setup", dl.Key, dl.Value); }
            else ed.AppendToSection(b.Section, b.Lines);
        }
        _active.Apply(ed);
        SetInfo(L("Einträge hinzugefügt."));
    }

    private string Rel(string p) => S.UseRelativePaths ? PathUtil.MakeRelative(p, _active?.SourceDirectory) : p;

    private void FileAssociation()
    {
        var exe = _active!.Model.Entries("Files").Select(e => e.Entry.Get("DestName") ?? Path.GetFileName(e.Entry.Get("Source") ?? ""))
            .FirstOrDefault(n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        var f = new FormDialog(L("Dateizuordnung anlegen"), "Verknüpft eine Dateierweiterung mit einem Programm. Erzeugt Registry-Einträge und setzt ChangesAssociations=yes.");
        var ext = f.AddText(L("Erweiterung"), ".myp", required: true);
        var type = f.AddText(L("Typname"), L("MeinProgramm.Datei"), required: true);
        var desc = f.AddText(L("Beschreibung"), L("Meine Datei"), required: true);
        var prog = f.AddText(L("Programm"), exe != null ? "{app}\\" + exe : "{app}\\MeinProgramm.exe", required: true);
        var icon = f.AddText(L("Symboldatei"), "");
        var idx = f.AddInt("Symbolindex", 0, 0, 9999);
        f.Validate = () => type.Value.Contains(' ') || type.Value.Contains('\\') ? L("Der Typname darf weder Leerzeichen noch „\\“ enthalten.") : null;
        if (!f.ShowDialog()) return;
        AppendBlocks(HelperGenerators.FileAssociation(ext.Value.Trim(), type.Value.Trim(), desc.Value, prog.Value, icon.Value, int.TryParse(idx.Value, out var i) ? i : 0));
    }

    private void InstallFonts()
    {
        var dlg = new ListEditDialog(L("Schriften installieren"), L("Je Zeile Schriftname (wie in der Systemsteuerung angezeigt) und Schriftdatei."), "Schriftname", L("Datei"),
            [], second => Ui.PickFile("Schriften (*.ttf;*.otf;*.fon)|*.ttf;*.otf;*.fon|Alle Dateien (*.*)|*.*") is { } p ? Rel(p) : null);
        if (dlg.ShowDialog() != true || dlg.Rows.Count == 0) return;
        AppendBlocks(HelperGenerators.InstallFonts(dlg.Rows.Select(r => (r.A, r.B))));
    }

    private void InternetShortcut()
    {
        var url = _active!.Model.GetDirective("Setup", "AppPublisherURL") ?? "https://";
        var f = new FormDialog(L("Internet-Verknüpfung anlegen"), L("Legt eine .url-Datei im Programmordner und eine Verknüpfung im Startmenü an."));
        var name = f.AddText(L("Dateiname"), "Website", required: true);
        var u = f.AddText(L("URL"), url, required: true);
        if (!f.ShowDialog()) return;
        AppendBlocks(HelperGenerators.InternetShortcut(name.Value.Trim(), u.Value.Trim()));
    }

    private void UninstallIcon()
    {
        var name = _active!.Model.GetDirective("Setup", "AppName");
        if (string.IsNullOrEmpty(name)) { Ui.Warn(L("Dazu muss in [Setup] die Direktive AppName gesetzt sein.")); return; }
        AppendBlocks(HelperGenerators.UninstallIcon(name.Contains('{') ? name : name));
    }

    private void OdbcProfile()
    {
        var drivers = new List<string>();
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ODBC\ODBCINST.INI\ODBC Drivers");
            if (k != null) drivers.AddRange(k.GetValueNames());
        }
        catch { }
        var f = new FormDialog(L("ODBC-Profil anlegen"), L("Legt eine System-Datenquelle (DSN) an. Weitere Werte unten als Name, Typ (string/dword) und Daten."));
        var name = f.AddText(L("Name der Datenquelle"), "", required: true);
        var drv = f.AddCombo(L("Treiber"), drivers, drivers.FirstOrDefault() ?? "", editable: true, required: true);
        var desc = f.AddText(L("Beschreibung"), "");
        var server = f.AddText(L("Server / Datenbankdatei"), "");
        if (!f.ShowDialog()) return;
        var values = new List<(string, string, string)>();
        string? driverDll = null;
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ODBC\ODBCINST.INI\" + drv.Value);
            driverDll = k?.GetValue("Driver") as string;
        }
        catch { }
        if (driverDll != null) values.Add(("Driver", "string", driverDll));
        if (desc.Value.Length > 0) values.Add(("Description", "string", desc.Value));
        if (server.Value.Length > 0) values.Add(("Server", "string", server.Value));
        AppendBlocks(HelperGenerators.OdbcProfile(name.Value.Trim(), drv.Value.Trim(), values));
    }

    private void BdeAlias()
    {
        var f = new FormDialog(L("BDE-Alias anlegen"), L("Die Borland Database Engine ist veraltet. Der Eintrag ruft ein Hilfsprogramm (bdealias.exe) auf, das mit installiert werden muss."));
        var alias = f.AddText(L("Alias"), "", required: true);
        var path = f.AddText(L("Datenpfad"), "{app}\\Daten", required: true);
        var drv = f.AddCombo(L("Treiber"), ["STANDARD", "PARADOX", "DBASE", "INTRBASE", "MSACCESS"], "STANDARD", editable: true, required: true);
        var del = f.AddCheck(L("Alias vor dem Anlegen löschen"), true);
        if (!f.ShowDialog()) return;
        AppendBlocks(HelperGenerators.BdeAlias(alias.Value, path.Value, drv.Value, del.Checked));
    }

    private void ImportToSection(string section)
    {
        if (_active == null) return;
        _active.ShowView(section);
        if (_active.CurrentViewObject is not SectionView v) return;
        switch (section)
        {
            case "INI": v.ImportIni(); break;
            case "Messages": v.ImportMessages(); break;
            default: v.ImportReg(null); break;
        }
    }

    private void Export(string section)
    {
        if (_active == null) return;
        var (filter, ext, text) = section switch
        {
            "INI" => ("INI-Dateien (*.ini)|*.ini", ".ini", Importers.ExportIni(_active.Model)),
            "Messages" => ("Meldungsdateien (*.isl)|*.isl", ".isl", Importers.ExportMessages(_active.Model)),
            _ => ("Registry-Dateien (*.reg)|*.reg", ".reg", Importers.ExportRegistry(_active.Model)),
        };
        var path = Ui.PickSaveFile(filter, null, _active.Directory, ext);
        if (path == null) return;
        File.WriteAllText(path, text, section == "Registry" ? System.Text.Encoding.Unicode : System.Text.Encoding.UTF8);
        SetInfo(L("Exportiert: ") + path);
    }

    private void ConfigureSignTools()
    {
        var dlg = new ListEditDialog(L("Sign-Tools"), L("Name und Befehl je Sign-Tool. Im Befehl steht $f für die zu signierende Datei, $q für ein Anführungszeichen. Im Skript: SignTool=Name."),
            L("Name"), "Befehl", S.SignTools.Select(t => (t.Name, t.Command)).ToList(), null);
        if (dlg.ShowDialog() != true) return;
        S.SignTools = dlg.Rows.Where(r => r.A.Trim().Length > 0).Select(r => new Core.Compiler.SignToolDef(r.A.Trim(), r.B)).ToList();
        S.Save();
    }

    public void ShowOptions(string? page)
    {
        var w = new OptionsWindow(this, page) { Owner = this };
        if (w.ShowDialog() != true) return;
        ApplySettingsToUi();
    }

    public void ApplySettingsToUi()
    {
        foreach (var d in Documents) { d.Editor.ApplySettings(S); d.InvalidateViews(); }
        ApplyWindowSettings();
        BuildToolbars();
        ApplyKeyBindings();
        BuildMenu();
        UpdateTitle();
        S.Save();
        var lang = Loc.Resolve(S.UiLanguage);
        if (!lang.Equals(Loc.Current, StringComparison.OrdinalIgnoreCase)) Loc.Set(lang);
    }

    // --- Überholte Direktiven
    private static readonly Dictionary<string, string> ObsoleteReplacement = new(StringComparer.OrdinalIgnoreCase)
    {
    };

    private static (int Line, DirectiveLine D)? ObsoleteAtCaret(ScriptDocument d)
    {
        int line = d.Editor.TextArea.Caret.Line - 1;
        var l = d.Model.Lines.ElementAtOrDefault(line);
        if (l == null || l.Kind != LineKind.Directive || !string.Equals(l.Section, "Setup", StringComparison.OrdinalIgnoreCase)) return null;
        if (!DirectiveLine.TryParse(l.Text, out var dl)) return null;
        var info = Core.Schema.InnoSchema.Instance.Directive(dl.Key);
        return info is { Obsolete: true } || ObsoleteReplacement.ContainsKey(dl.Key) ? (line, dl) : null;
    }

    private void ConvertObsolete(ScriptDocument d)
    {
        if (ObsoleteAtCaret(d) is not { } o) return;
        var ed = d.BeginEdit();
        if (ObsoleteReplacement.TryGetValue(o.D.Key, out var repl) && d.Model.GetDirective("Setup", repl) == null)
        {
            ed.ReplaceLine(o.Line, DirectiveLine.Format(repl, o.D.Value));
            d.Apply(ed);
            return;
        }
        if (Ui.Ask(LF("„{0}“ wird von Inno Setup 7 nicht mehr unterstützt. Die Zeile auskommentieren?", o.D.Key)))
        {
            ed.ReplaceLine(o.Line, "; " + d.Model.Lines[o.Line].Text);
            d.Apply(ed);
        }
    }
}
