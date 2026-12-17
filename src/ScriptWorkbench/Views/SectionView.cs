using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using K = System.Windows.Input.Key;
using System.Windows.Media;
using ScriptWorkbench.Core.Generators;
using ScriptWorkbench.Core.IO;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Core.Settings;
using ScriptWorkbench.Dialogs;
using ScriptWorkbench.Documents;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench.Views;

public sealed class SectionRow
{
    public required ScriptLine Line { get; init; }
    public Entry? Entry { get; init; }
    public DirectiveLine? Directive { get; init; }
    public string KindText { get; init; } = "";
    public bool IsSpecial => Entry == null && Directive == null;

    public string this[string key]
    {
        get
        {
            if (IsSpecial) return key == FirstColumn ? Line.Text.Trim() : "";
            if (Directive is { } d)
            {
                var (lang, name) = d.SplitKey();
                return key switch { "_id" => name, "_lang" => lang ?? "", "_text" => d.Value, _ => "" };
            }
            var e = Entry!;
            return key switch
            {
                "_type" => FileType(e.Get("Source")),
                "_srcdir" => SafeDir(e.Get("Source")),
                "Source" => SafeName(e.Get("Source")),
                _ => e.Get(key) ?? "",
            };
        }
    }

    public string FirstColumn { get; init; } = "";

    private static string SafeName(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        try { return Path.GetFileName(s) is { Length: > 0 } n ? n : s; } catch { return s; }
    }

    private static string SafeDir(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        try { return Path.GetDirectoryName(s) ?? ""; } catch { return ""; }
    }

    private static string FileType(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.Contains('*') || s.Contains('?')) return "Platzhalter";
        try { var ext = Path.GetExtension(s); return ext.Length > 0 ? ext.TrimStart('.').ToUpperInvariant() : L("Datei"); } catch { return ""; }
    }

    public Brush Foreground => IsSpecial ? (Line.Kind == LineKind.Preprocessor ? Brushes.Olive : Brushes.SeaGreen) : Brushes.Black;
    public FontStyle FontStyle => IsSpecial ? FontStyles.Italic : FontStyles.Normal;
}

/// <summary>Tabellenansicht eines Eintragsabschnitts bzw. von [Messages]/[CustomMessages].</summary>
public sealed class SectionView : DockPanel, IScriptView
{
    private readonly ScriptDocument _doc;
    private readonly DataGrid _grid = new();
    private readonly ToolBar _toolbar = new();
    private readonly TextBlock _empty = new();
    private List<SectionRow> _rows = new();

    public string Key { get; }
    public string Section => Key;
    private bool IsMessages => SectionColumns.IsMessages(Key);
    private static AppSettings S => AppState.Settings;

    public SectionView(ScriptDocument doc, string section)
    {
        _doc = doc; Key = section;
        Background = Brushes.White;
        var header = new Border { Background = (Brush)Application.Current.FindResource("PaperBrush"), BorderBrush = (Brush)Application.Current.FindResource("LineBrush"), BorderThickness = new Thickness(0, 0, 0, 1) };
        var hp = new DockPanel();
        hp.Children.Add(new TextBlock
        {
            Text = $"[{section}]  {SectionColumns.Title(section)}", Margin = new Thickness(10, 6, 16, 6), FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.FindResource("InkBrush"), VerticalAlignment = VerticalAlignment.Center, FontSize = 13.5,
        });
        _toolbar.Background = Brushes.Transparent;
        ToolBar.SetOverflowMode(_toolbar, OverflowMode.AsNeeded);
        var tray = new ToolBarTray { Background = Brushes.Transparent, IsLocked = true };
        tray.ToolBars.Add(_toolbar);
        hp.Children.Add(tray);
        header.Child = hp;
        DockPanel.SetDock(header, Dock.Top);
        Children.Add(header);

        _empty.Text = L("Der Abschnitt hat noch keine Einträge. Mit „Neues Element“ (Einfg) einen anlegen") +
                      (section.Equals("Files", StringComparison.OrdinalIgnoreCase) ? L(" oder Dateien hierher ziehen.") : ".");
        _empty.Foreground = (Brush)Application.Current.FindResource("MutedTextBrush");
        _empty.Margin = new Thickness(14, 10, 14, 0);
        DockPanel.SetDock(_empty, Dock.Top);
        Children.Add(_empty);

        _grid.IsReadOnly = true;
        _grid.SelectionMode = DataGridSelectionMode.Extended;
        _grid.CanUserReorderColumns = true;
        _grid.CanUserSortColumns = false;
        _grid.FontSize = 12.5;
        _grid.BorderThickness = new Thickness(0);
        _grid.MouseDoubleClick += (_, e) => { if (e.OriginalSource is FrameworkElement { DataContext: SectionRow }) EditSelected(); };
        _grid.PreviewKeyDown += OnKey;
        _grid.ColumnReordered += (_, _) => SaveColumns();
        _grid.AllowDrop = true;
        _grid.Drop += OnDrop;
        _grid.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        var rowStyle = new Style(typeof(DataGridRow));
        rowStyle.Setters.Add(new Setter(Control.ForegroundProperty, new Binding(nameof(SectionRow.Foreground))));
        rowStyle.Setters.Add(new Setter(Control.FontStyleProperty, new Binding(nameof(SectionRow.FontStyle))));
        _grid.RowStyle = rowStyle;
        Children.Add(_grid);
        BuildToolbar();
        RebuildColumns();
        _grid.ContextMenu = BuildContextMenu();
    }

    // --- Spalten
    public void RebuildColumns()
    {
        _grid.Columns.Clear();
        _grid.GridLinesVisibility = S.GridLines ? DataGridGridLinesVisibility.All : DataGridGridLinesVisibility.None;
        var cols = SectionColumns.For(Key);
        S.Columns.TryGetValue(Key, out var saved);
        var ordered = cols.Select(c => (c, set: saved?.FirstOrDefault(x => x.Name == c.Param)))
            .OrderBy(x => saved == null || x.set == null ? cols.IndexOf(x.c) + 1000 : saved.IndexOf(x.set)).ToList();
        foreach (var (c, set) in ordered)
        {
            var key = c.Param.Replace('#', '_');
            var col = new DataGridTextColumn
            {
                Header = L(c.Header), Binding = new Binding($"[{key}]"), Width = set?.Width ?? DefaultWidth(c.Param),
                Visibility = set == null ? (cols.IndexOf(c) < 8 || IsMessages ? Visibility.Visible : Visibility.Collapsed) : set.Visible ? Visibility.Visible : Visibility.Collapsed,
            };
            col.SetValue(TagProperty, c.Param);
            _grid.Columns.Add(col);
        }
    }

    private static double DefaultWidth(string p) => p switch
    {
        "Source" or "Filename" or "Name" or "Subkey" or "ValueData" or "Description" or "#text" => 200,
        "Flags" => 180, "DestDir" or "#srcdir" or "MessagesFile" => 160, "#type" or "Root" or "Type" or "#lang" => 80, _ => 120,
    };

    private void SaveColumns()
    {
        S.Columns[Key] = _grid.Columns.OrderBy(c => c.DisplayIndex).Select(c => new ColumnSetting
        {
            Name = (string)c.GetValue(TagProperty), Visible = c.Visibility == Visibility.Visible, Width = c.ActualWidth > 0 ? c.ActualWidth : 120,
        }).ToList();
    }

    public void CustomizeColumns()
    {
        var items = _grid.Columns.OrderBy(c => c.DisplayIndex).Select(c => new CheckItem((string)c.Header, c.Visibility == Visibility.Visible, tag: c)).ToList();
        var dlg = new ChecklistDialog(L("Ansicht anpassen"), L("Spalten auswählen, die in dieser Ansicht angezeigt werden. Die Auswahl gilt für diesen Abschnitt in allen Skripten."), items, 1);
        if (!dlg.ShowDialog()) return;
        foreach (var it in items) ((DataGridColumn)it.Tag!).Visibility = it.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        SaveColumns();
    }

    // --- Daten
    public void Refresh()
    {
        var selectedLines = _grid.SelectedItems.OfType<SectionRow>().Select(r => r.Line.Index).ToHashSet();
        var m = _doc.Model;
        var rows = new List<SectionRow>();
        var first = SectionColumns.For(Key)[0].Param.Replace('#', '_');
        foreach (var l in m.LinesOfSection(Key))
        {
            switch (l.Kind)
            {
                case LineKind.Entry when !IsMessages:
                    rows.Add(new SectionRow { Line = l, Entry = Entry.Parse(l.Text), FirstColumn = first });
                    break;
                case LineKind.Directive when IsMessages && DirectiveLine.TryParse(l.Text, out var d):
                    rows.Add(new SectionRow { Line = l, Directive = d, FirstColumn = first });
                    break;
                case LineKind.Comment or LineKind.Preprocessor when S.ShowCommentsInSections:
                    rows.Add(new SectionRow { Line = l, FirstColumn = first });
                    break;
            }
        }
        _rows = rows;
        _grid.ItemsSource = rows;
        _empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var r in rows.Where(r => selectedLines.Contains(r.Line.Index))) _grid.SelectedItems.Add(r);
    }

    private List<SectionRow> Selected => _grid.SelectedItems.OfType<SectionRow>().OrderBy(r => r.Line.Index).ToList();

    private void SelectLinesAfterRefresh(IEnumerable<int> lineIndices)
    {
        var set = lineIndices.ToHashSet();
        _grid.SelectedItems.Clear();
        foreach (var r in _rows.Where(r => set.Contains(r.Line.Index))) _grid.SelectedItems.Add(r);
        if (_grid.SelectedItems.Count > 0) _grid.ScrollIntoView(_grid.SelectedItems[0]);
        _grid.Focus();
    }

    // --- Toolbar und Kontextmenü
    private Button Tb(string glyph, string tip, Action a, bool text = false)
    {
        tip = L(tip);
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Glyphs.Icon(glyph, 15));
        if (text) sp.Children.Add(new TextBlock { Text = tip, Margin = new Thickness(5, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Content = sp, ToolTip = tip, Padding = new Thickness(4, 2, 4, 2), MinWidth = 0, MinHeight = 0 };
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => a();
        _toolbar.Items.Add(b);
        return b;
    }

    private void BuildToolbar()
    {
        Tb(Glyphs.Add, "Neues Element", NewItem, true);
        Tb(Glyphs.Properties, "Eigenschaften", EditSelected);
        Tb(Glyphs.Delete, "Element löschen", DeleteSelected);
        _toolbar.Items.Add(new Separator());
        Tb(Glyphs.Cut, "Ausschneiden", Cut);
        Tb(Glyphs.Copy, "Kopieren", Copy);
        Tb(Glyphs.Paste, "Einfügen", Paste);
        _toolbar.Items.Add(new Separator());
        Tb(Glyphs.Up, "Nach oben", () => Move(-1));
        Tb(Glyphs.Down, "Nach unten", () => Move(1));
        _toolbar.Items.Add(new Separator());
        if (Key.Equals("Files", StringComparison.OrdinalIgnoreCase))
        {
            Tb(Glyphs.File, "Dateien hinzufügen …", AddFiles, true);
            Tb(Glyphs.Folder, "Ordner hinzufügen …", () => AddFolder(null), true);
            Tb(Glyphs.Check, "Vorhandene Dateien prüfen", VerifyFiles);
            _toolbar.Items.Add(new Separator());
        }
        if (Key.Equals("Languages", StringComparison.OrdinalIgnoreCase)) { Tb(Glyphs.Language, "Standard-Sprachen hinzufügen …", AddStandardLanguages, true); _toolbar.Items.Add(new Separator()); }
        if (Key.Equals("Registry", StringComparison.OrdinalIgnoreCase)) { Tb(Glyphs.Import, "Registry-Datei importieren …", () => ImportReg(null), true); _toolbar.Items.Add(new Separator()); }
        if (Key.Equals("INI", StringComparison.OrdinalIgnoreCase)) { Tb(Glyphs.Import, "INI-Datei importieren …", ImportIni, true); _toolbar.Items.Add(new Separator()); }
        if (Key.Equals("Messages", StringComparison.OrdinalIgnoreCase)) { Tb(Glyphs.Import, "Meldungsdatei importieren …", ImportMessages, true); _toolbar.Items.Add(new Separator()); }
        Tb(Glyphs.Script, "Im Skript anzeigen", ShowInScript);
        Tb(Glyphs.Columns, "Ansicht anpassen …", CustomizeColumns);
        Tb(Glyphs.Help, "Hilfe zu diesem Abschnitt", () => HelpService.ShowTopic(HelpService.TopicFor(Key, Key)));
    }

    private ContextMenu BuildContextMenu()
    {
        var cm = new ContextMenu();
        MenuItem Mi(string header, string? gesture, Action a, string? glyph = null)
        {
            var mi = new MenuItem { Header = L(header), InputGestureText = gesture is "Entf" ? AppCommand.DisplayGesture("Delete") : gesture is "Strg+V" ? AppCommand.DisplayGesture("Ctrl+V") : gesture is "Strg+C" ? AppCommand.DisplayGesture("Ctrl+C") : gesture is "Strg+X" ? AppCommand.DisplayGesture("Ctrl+X") : gesture is "Einfg" ? AppCommand.DisplayGesture("Insert") : gesture ?? "" };
            if (glyph != null) mi.Icon = Glyphs.Icon(glyph, 14);
            mi.Click += (_, _) => a();
            cm.Items.Add(mi);
            return mi;
        }
        Mi("_Neues Element", "Einfg", NewItem, Glyphs.Add);
        Mi("_Eigenschaften", "Eingabe", EditSelected, Glyphs.Properties);
        Mi("Element _löschen", "Entf", DeleteSelected, Glyphs.Delete);
        Mi(L("Alle löschen"), null, DeleteAll);
        cm.Items.Add(new Separator());
        Mi("Ausschneiden", "Strg+X", Cut, Glyphs.Cut);
        Mi("Kopieren", "Strg+C", Copy, Glyphs.Copy);
        Mi("Einfügen", "Strg+V", Paste, Glyphs.Paste);
        Mi("Duplizieren", "Strg+D", Duplicate);
        cm.Items.Add(new Separator());
        Mi("Nach oben", "Strg+↑", () => Move(-1), Glyphs.Up);
        Mi("Nach unten", "Strg+↓", () => Move(1), Glyphs.Down);
        Mi("An den Anfang", "Strg+Pos1", () => Move(int.MinValue), Glyphs.Top);
        Mi("Ans Ende", "Strg+Ende", () => Move(int.MaxValue), Glyphs.Bottom);
        cm.Items.Add(new Separator());
        var special = new MenuItem { Header = L("Spezielle Elemente") };
        foreach (var (h, kind) in new[] { ("Kommentarzeile …", 0), ("Leerzeile", 1), (L("ISPP-Zeile …"), 2) })
        {
            var mi = new MenuItem { Header = h };
            mi.Click += (_, _) => InsertSpecial(kind);
            special.Items.Add(mi);
        }
        cm.Items.Add(special);
        if (Key.Equals("Files", StringComparison.OrdinalIgnoreCase))
        {
            cm.Items.Add(new Separator());
            Mi("Dateien hinzufügen …", null, AddFiles, Glyphs.File);
            Mi("Ordner hinzufügen …", null, () => AddFolder(null), Glyphs.Folder);
            Mi("Vorhandene Dateien prüfen", null, VerifyFiles, Glyphs.Check);
            var paths = new MenuItem { Header = L("Pfade umwandeln") };
            var rel = new MenuItem { Header = L("Relativ") }; rel.Click += (_, _) => ConvertPaths(true);
            var abs = new MenuItem { Header = L("Absolut") }; abs.Click += (_, _) => ConvertPaths(false);
            paths.Items.Add(rel); paths.Items.Add(abs);
            cm.Items.Add(paths);
            Mi("Quellordner öffnen", null, OpenSourceFolder, Glyphs.Folder);
        }
        cm.Items.Add(new Separator());
        Mi("Im Skript anzeigen", null, ShowInScript, Glyphs.Script);
        Mi("Alles markieren", "Strg+A", () => _grid.SelectAll(), Glyphs.SelectAll);
        Mi("Ansicht anpassen …", null, CustomizeColumns, Glyphs.Columns);
        return cm;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        switch (e.Key)
        {
            case K.Insert when Keyboard.Modifiers == ModifierKeys.None: NewItem(); break;
            case K.Delete when Keyboard.Modifiers == ModifierKeys.None: DeleteSelected(); break;
            case K.Enter when Keyboard.Modifiers == ModifierKeys.None: EditSelected(); break;
            case K.Z when ctrl: _doc.Editor.Undo(); break;
            case K.Y when ctrl: _doc.Editor.Redo(); break;
            case K.X when ctrl: Cut(); break;
            case K.C when ctrl: Copy(); break;
            case K.V when ctrl: Paste(); break;
            case K.D when ctrl: Duplicate(); break;
            case K.Up when ctrl: Move(-1); break;
            case K.Down when ctrl: Move(1); break;
            case K.Home when ctrl: Move(int.MinValue); break;
            case K.End when ctrl: Move(int.MaxValue); break;
            default: return;
        }
        e.Handled = true;
    }

    // --- Befehle
    public void NewItem()
    {
        string? line = IsMessages ? MessageDialog.Edit(_doc, Key, null) : EntryDialog.Edit(_doc, Key, null);
        if (line == null) return;
        InsertLines([line]);
    }

    private void InsertLines(IReadOnlyList<string> lines)
    {
        var sel = Selected;
        var ed = _doc.BeginEdit();
        int target;
        if (sel.Count > 0)
        {
            target = sel[^1].Line.Index + 1;
            ed.InsertLinesBefore(target, lines);
        }
        else
        {
            var section = _doc.Model.FindSection(Key);
            target = -1;
            ed.AppendToSection(Key, lines);
        }
        _doc.Apply(ed);
        if (target < 0)
        {
            var last = _doc.Model.LinesOfSection(Key).Where(l => l.Kind is LineKind.Entry or LineKind.Directive).Select(l => l.Index).ToList();
            SelectLinesAfterRefresh(last.TakeLast(lines.Count));
        }
        else SelectLinesAfterRefresh(Enumerable.Range(target, lines.Count));
    }

    public void EditSelected()
    {
        var r = Selected.FirstOrDefault();
        if (r == null) return;
        string? line;
        if (r.IsSpecial)
        {
            var f = new FormDialog(L("Spezielles Element"), L("Text der Kommentar- bzw. ISPP-Zeile."));
            var t = f.AddText(L("Zeile"), r.Line.Text, multiline: false);
            if (!f.ShowDialog()) return;
            line = t.Value;
        }
        else line = IsMessages ? MessageDialog.Edit(_doc, Key, r.Line.Text) : EntryDialog.Edit(_doc, Key, r.Line.Text);
        if (line == null || line == r.Line.Text) return;
        var ed = _doc.BeginEdit();
        ed.ReplaceLine(r.Line.Index, line);
        _doc.Apply(ed);
        SelectLinesAfterRefresh([r.Line.Index]);
    }

    public void DeleteSelected()
    {
        var sel = Selected;
        if (sel.Count == 0) return;
        if (sel.Count > 1 && !Ui.Ask(LF("{0} Einträge löschen?", sel.Count))) return;
        var ed = _doc.BeginEdit();
        foreach (var r in sel) ed.DeleteLine(r.Line.Index);
        _doc.Apply(ed);
    }

    private void DeleteAll()
    {
        if (_rows.Count == 0 || !Ui.Ask(LF("Alle {0} Einträge in [{1}] löschen?", _rows.Count, Key))) return;
        var ed = _doc.BeginEdit();
        foreach (var r in _rows) ed.DeleteLine(r.Line.Index);
        _doc.Apply(ed);
    }

    private void Copy()
    {
        var sel = Selected;
        if (sel.Count == 0) return;
        try { Clipboard.SetText(string.Join("\r\n", sel.Select(r => r.Line.Text))); } catch { }
    }

    private void Cut() { Copy(); DeleteSelected(); }

    private void Paste()
    {
        string text;
        try { text = Clipboard.GetText(); } catch { return; }
        var lines = ScriptModel.SplitLines(text).Select(l => l.Text).Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0) return;
        InsertLines(lines);
    }

    private void Duplicate()
    {
        var sel = Selected;
        if (sel.Count == 0) return;
        InsertLines(sel.Select(r => r.Line.Text).ToList());
    }

    /// <summary>Verschiebt die Auswahl: -1/1 um eine Zeile, MinValue an den Anfang, MaxValue ans Ende.</summary>
    private void Move(int dir)
    {
        var selected = Selected.Select(r => r.Line.Index).ToHashSet();
        if (selected.Count == 0) return;
        var order = _rows.ToList();
        var texts = order.Select(r => r.Line.Text).ToList();
        if (dir == int.MinValue || dir == int.MaxValue)
        {
            var sel = order.Where(r => selected.Contains(r.Line.Index)).ToList();
            var rest = order.Where(r => !selected.Contains(r.Line.Index)).ToList();
            order = dir == int.MinValue ? sel.Concat(rest).ToList() : rest.Concat(sel).ToList();
        }
        else if (dir < 0)
        {
            for (int i = 1; i < order.Count; i++)
                if (selected.Contains(order[i].Line.Index) && !selected.Contains(order[i - 1].Line.Index))
                    (order[i - 1], order[i]) = (order[i], order[i - 1]);
        }
        else
        {
            for (int i = order.Count - 2; i >= 0; i--)
                if (selected.Contains(order[i].Line.Index) && !selected.Contains(order[i + 1].Line.Index))
                    (order[i + 1], order[i]) = (order[i], order[i + 1]);
        }
        var ed = _doc.BeginEdit();
        var newSel = new List<int>();
        bool changed = false;
        for (int i = 0; i < _rows.Count; i++)
        {
            if (order[i].Line.Text != texts[i]) { ed.ReplaceLine(_rows[i].Line.Index, order[i].Line.Text); changed = true; }
            if (selected.Contains(order[i].Line.Index)) newSel.Add(_rows[i].Line.Index);
        }
        if (!changed) return;
        _doc.Apply(ed);
        SelectLinesAfterRefresh(newSel);
    }

    private void InsertSpecial(int kind)
    {
        string line;
        if (kind == 1) line = "";
        else
        {
            var f = new FormDialog(kind == 0 ? "Kommentarzeile" : L("ISPP-Zeile"),
                kind == 0 ? "Text des Kommentars (ohne Semikolon)." : L("Präprozessor-Anweisung, z. B. #define Name \"Wert\"."));
            var t = f.AddText(kind == 0 ? "Kommentar" : "Anweisung", kind == 0 ? "" : "#", required: true);
            if (!f.ShowDialog()) return;
            line = kind == 0 ? "; " + t.Value : t.Value.StartsWith('#') ? t.Value : "#" + t.Value;
        }
        InsertLines([line]);
    }

    private void ShowInScript()
    {
        var r = Selected.FirstOrDefault();
        if (r != null) _doc.ShowLine(r.Line.Index);
        else if (_doc.Model.FindSection(Key) is { } s) _doc.ShowLine(s.HeaderLine);
        else _doc.ShowView("Script");
    }

    // --- [Files]
    private string RelPath(string path) => S.UseRelativePaths ? PathUtil.MakeRelative(path, _doc.SourceDirectory) : path;

    public void AddFiles()
    {
        var files = Ui.PickFiles(initialDir: _doc.SourceDirectory);
        AddFilePaths(files);
    }

    private void AddFilePaths(IEnumerable<string> files)
    {
        var lines = files.Select(f =>
        {
            var e = new Entry();
            e.Set("Source", RelPath(f));
            e.Set("DestDir", "{app}");
            e.Set("Flags", "ignoreversion");
            return e.ToText();
        }).ToList();
        if (lines.Count > 0) InsertLines(lines);
    }

    public void AddFolder(string? folder)
    {
        folder ??= Ui.PickFolder(_doc.SourceDirectory);
        if (folder == null) return;
        var f = new FormDialog(L("Ordner hinzufügen"), folder);
        var dest = f.AddCombo(L("Zielordner"), ["{app}", "{app}\\" + Path.GetFileName(folder), "{commonappdata}", "{userappdata}", "{tmp}"], "{app}");
        var mask = f.AddText(L("Platzhalter"), "*");
        var recurse = f.AddCheck(L("Unterordner einbeziehen"), true);
        var dirs = f.AddCheck(L("[Dirs]-Einträge für leere Ordner anlegen"), false);
        var external = f.AddCheck(L("Dateien zur Installationszeit kopieren (external)"), false);
        var single = f.AddCheck(L("Jede Datei als eigenen Eintrag anlegen"), false);
        if (!f.ShowDialog()) return;
        var lines = new List<string>();
        var dirLines = new List<string>();
        string Flags(params string[] extra) => string.Join(' ', new[] { "ignoreversion" }.Concat(external.Checked ? ["external"] : []).Concat(extra));
        if (!single.Checked)
        {
            var e = new Entry();
            e.Set("Source", RelPath(Path.Combine(folder, mask.Value.Length > 0 ? mask.Value : "*")));
            e.Set("DestDir", dest.Value);
            e.Set("Flags", Flags(recurse.Checked ? ["recursesubdirs", "createallsubdirs"] : []));
            lines.Add(e.ToText());
        }
        else
        {
            var opt = recurse.Checked ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            foreach (var file in Directory.EnumerateFiles(folder, mask.Value.Length > 0 ? mask.Value : "*", opt))
            {
                var rel = Path.GetRelativePath(folder, Path.GetDirectoryName(file)!);
                var e = new Entry();
                e.Set("Source", RelPath(file));
                e.Set("DestDir", rel == "." ? dest.Value : dest.Value + "\\" + rel);
                e.Set("Flags", Flags());
                lines.Add(e.ToText());
            }
        }
        if (dirs.Checked && recurse.Checked)
        {
            foreach (var d in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).Where(d => !Directory.EnumerateFileSystemEntries(d).Any()))
            {
                var e = new Entry();
                e.Set(L("Name"), dest.Value + "\\" + Path.GetRelativePath(folder, d));
                dirLines.Add(e.ToText());
            }
        }
        if (lines.Count == 0) { Ui.Info(L("Im Ordner wurden keine passenden Dateien gefunden.")); return; }
        if (dirLines.Count > 0)
        {
            var ed = _doc.BeginEdit();
            ed.AppendToSection("Dirs", dirLines);
            _doc.Apply(ed);
        }
        InsertLines(lines);
    }

    private void VerifyFiles()
    {
        if (_doc.FilePath == null) { Ui.Info(L("Das Skript muss dazu zuerst gespeichert werden.")); return; }
        var baseDir = _doc.SourceDirectory;
        var missing = new List<string>();
        foreach (var r in _rows.Where(r => r.Entry != null))
        {
            var src = r.Entry!.Get("Source");
            if (string.IsNullOrEmpty(src) || src.Contains('{') || r.Entry.GetList("Flags").Contains("external", StringComparer.OrdinalIgnoreCase)) continue;
            var full = PathUtil.MakeAbsolute(src, baseDir);
            bool ok = src.Contains('*') || src.Contains('?')
                ? Directory.Exists(Path.GetDirectoryName(full)) && Directory.EnumerateFiles(Path.GetDirectoryName(full)!, Path.GetFileName(full)).Any()
                : File.Exists(full);
            if (!ok) missing.Add(LF("Zeile {0}: {1}", r.Line.Index + 1, src));
        }
        if (missing.Count == 0) Ui.Info(L("Alle Quelldateien sind vorhanden."));
        else Ui.Warn(LF("{0} Quelldatei(en) nicht gefunden:\n\n", missing.Count) + string.Join("\n", missing.Take(40)) + (missing.Count > 40 ? "\n…" : ""));
    }

    private void ConvertPaths(bool relative)
    {
        var rows = Selected.Count > 0 ? Selected : _rows;
        var baseDir = _doc.SourceDirectory;
        if (baseDir == null) { Ui.Info(L("Das Skript muss dazu zuerst gespeichert werden.")); return; }
        var ed = _doc.BeginEdit();
        foreach (var r in rows.Where(r => r.Entry != null))
        {
            var src = r.Entry!.Get("Source");
            if (src == null) continue;
            var n = relative ? PathUtil.MakeRelative(PathUtil.MakeAbsolute(src, baseDir), baseDir) : PathUtil.MakeAbsolute(src, baseDir);
            if (n == src) continue;
            var e = r.Entry.Clone();
            e.Set("Source", n);
            ed.ReplaceLine(r.Line.Index, e.ToText());
        }
        _doc.Apply(ed);
    }

    private void OpenSourceFolder()
    {
        var r = Selected.FirstOrDefault(x => x.Entry != null);
        var src = r?.Entry!.Get("Source");
        if (src == null) return;
        var dir = Path.GetDirectoryName(PathUtil.MakeAbsolute(src, _doc.SourceDirectory));
        if (dir != null && Directory.Exists(dir)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        else Ui.Warn(L("Der Quellordner existiert nicht."));
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        if (Key.Equals("Registry", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var p in paths.Where(p => p.EndsWith(".reg", StringComparison.OrdinalIgnoreCase))) ImportReg(p);
            return;
        }
        if (!Key.Equals("Files", StringComparison.OrdinalIgnoreCase)) return;
        AddFilePaths(paths.Where(File.Exists));
        foreach (var d in paths.Where(Directory.Exists)) AddFolder(d);
    }

    // --- Importe
    public void ImportReg(string? path)
    {
        path ??= Ui.PickFile("Registry-Dateien (*.reg)|*.reg");
        if (path == null) return;
        try
        {
            var lines = Importers.FromRegFile(Importers.ReadText(path));
            if (lines.Count == 0) { Ui.Info(L("Die Datei enthält keine Registry-Einträge.")); return; }
            var ed = _doc.BeginEdit(); ed.AppendToSection("Registry", lines); _doc.Apply(ed);
        }
        catch (Exception ex) { Ui.Error(L("Import fehlgeschlagen: ") + ex.Message); }
    }

    public void ImportIni()
    {
        var path = Ui.PickFile("INI-Dateien (*.ini)|*.ini|Alle Dateien (*.*)|*.*");
        if (path == null) return;
        var f = new FormDialog(L("INI-Datei importieren"), L("Zieldatei, in die Setup die Werte schreibt."));
        var target = f.AddText(L("Zieldatei"), "{app}\\" + Path.GetFileName(path), required: true);
        if (!f.ShowDialog()) return;
        var lines = Importers.FromIni(Importers.ReadText(path), target.Value);
        if (lines.Count == 0) { Ui.Info(L("Die Datei enthält keine Schlüssel.")); return; }
        var ed = _doc.BeginEdit(); ed.AppendToSection("INI", lines); _doc.Apply(ed);
    }

    public void ImportMessages()
    {
        var path = Ui.PickFile("Meldungsdateien (*.isl)|*.isl|Alle Dateien (*.*)|*.*", AppState.Installation?.LanguagesDirectory);
        if (path == null) return;
        var langs = _doc.Model.EntryNames("Languages").ToList();
        var f = new FormDialog(L("Meldungsdatei importieren"), L("Optional einer Sprache aus [Languages] zuordnen."));
        var lang = f.AddCombo(L("Sprache"), new[] { "" }.Concat(langs), "", editable: true);
        if (!f.ShowDialog()) return;
        var lines = Importers.FromMessagesFile(Importers.ReadText(path), lang.Value.Length > 0 ? lang.Value : null);
        var ed = _doc.BeginEdit(); ed.AppendToSection("Messages", lines); _doc.Apply(ed);
    }

    public void AddStandardLanguages()
    {
        var inst = AppState.Installation;
        if (inst == null) { Ui.Warn(L("Inno Setup wurde nicht gefunden.")); return; }
        var existing = _doc.Model.Entries("Languages").Select(e => e.Entry.Get("MessagesFile") ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = LanguageFiles.All(inst).Select(l => new CheckItem(l.Name, existing.Contains(l.MessagesFile), l.MessagesFile, l)).ToList();
        var dlg = new ChecklistDialog(L("Standard-Sprachen hinzufügen"), "Sprachdateien aus dem Inno-Setup-Verzeichnis.", items);
        if (!dlg.ShowDialog()) return;
        var lines = dlg.CheckedItems.Select(i => (WizardLanguage)i.Tag!).Where(l => !existing.Contains(l.MessagesFile))
            .Select(l => $"Name: \"{l.Name}\"; MessagesFile: \"{l.MessagesFile}\"").ToList();
        if (lines.Count > 0) InsertLines(lines);
    }
}

public static class LanguageFiles
{
    public static List<WizardLanguage> All(Core.Compiler.InnoSetupInstallation inst)
    {
        var list = new List<WizardLanguage> { new() { Name = "english", MessagesFile = "compiler:Default.isl" } };
        if (Directory.Exists(inst.LanguagesDirectory))
            foreach (var f in Directory.GetFiles(inst.LanguagesDirectory, "*.isl").OrderBy(f => f))
            {
                var n = Path.GetFileNameWithoutExtension(f);
                list.Add(new() { Name = n.ToLowerInvariant(), MessagesFile = "compiler:Languages\\" + Path.GetFileName(f) });
            }
        return list;
    }
}
