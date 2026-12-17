using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ScriptWorkbench.Core.IO;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Core.Schema;
using ScriptWorkbench.Documents;
using ScriptWorkbench.Infrastructure;
using ScriptWorkbench.Views;

namespace ScriptWorkbench.Dialogs;

/// <summary>Eigenschaftsdialog für einen Eintrag; die Felder kommen aus dem Schema des Abschnitts.</summary>
public sealed class EntryDialog : Window
{
    private static readonly HashSet<string> ExtraParams = new(StringComparer.OrdinalIgnoreCase)
        { "MinVersion", "OnlyBelowVersion", "Check", "BeforeInstall", "AfterInstall", "Permissions", "Attribs" };
    private static readonly HashSet<string> ListParams = new(StringComparer.OrdinalIgnoreCase) { "Components", "Tasks", "Languages" };
    private static readonly HashSet<string> FileParams = new(StringComparer.OrdinalIgnoreCase)
        { "Source", "MessagesFile", "LicenseFile", "InfoBeforeFile", "InfoAfterFile", "IconFilename" };
    private static readonly string[][] Exclusive =
    [
        ["32bit", "64bit"], ["nowait", "waituntilidle", "waituntilterminated"], ["runhidden", "runminimized", "runmaximized"],
        ["uninsdeletekey", "uninsdeletekeyifempty"], ["runascurrentuser", "runasoriginaluser"], ["exclusive", "checkablealone"],
    ];

    private readonly ScriptDocument _doc;
    private readonly string _section;
    private readonly SectionInfo _info;
    private readonly Entry _entry;
    private readonly Dictionary<string, Func<string>> _getters = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<CheckBox> _flagBoxes = new();
    public string? Result { get; private set; }

    public static string? Edit(ScriptDocument doc, string section, string? line)
    {
        var info = InnoSchema.Instance.Section(section);
        if (info == null) { Ui.Warn(LF("Für [{0}] gibt es keinen Eigenschaftsdialog.", section)); return null; }
        var dlg = new EntryDialog(doc, section, info, line == null ? new Entry() : Entry.Parse(line));
        return dlg.ShowDialog() == true ? dlg.Result : null;
    }

    /// <summary>Nur für den Selbsttest: Dialog aufbauen, ohne ihn anzuzeigen.</summary>
    internal static Window? Build(ScriptDocument doc, string section, string? line)
    {
        var info = InnoSchema.Instance.Section(section);
        return info == null ? null : new EntryDialog(doc, section, info, line == null ? new Entry() : Entry.Parse(line));
    }

    private EntryDialog(ScriptDocument doc, string section, SectionInfo info, Entry entry)
    {
        _doc = doc; _section = section; _info = info; _entry = entry.Clone();
        Ui.ApplyDialogStyle(this);
        Title = LF("Eigenschaften – [{0}]", section);
        Width = 640; Height = 600; MinWidth = 520; MinHeight = 420;
        ResizeMode = ResizeMode.CanResizeWithGrip;

        var root = new DockPanel();
        var band = new Border { Style = (Style)FindResource("DialogBand") };
        var bs = new StackPanel();
        bs.Children.Add(new TextBlock { Text = SectionColumns.Title(section), Style = (Style)FindResource("DialogBandTitle") });
        bs.Children.Add(new TextBlock { Text = LF("Eintrag in [{0}]. Leere Felder werden nicht ins Skript geschrieben. F1 öffnet die Hilfe von Inno Setup.", section), Style = (Style)FindResource("DialogBandText") });
        band.Child = bs;
        DockPanel.SetDock(band, Dock.Top);
        root.Children.Add(band);

        var bar = new Border { Style = (Style)FindResource("ButtonBar") };
        var barDock = new DockPanel();
        var ok = new Button { Content = L("OK"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
        var cancel = new Button { Content = L("Abbrechen"), IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
        var help = new Button { Content = L("Hilfe"), };
        ok.Click += (_, _) => Accept();
        help.Click += (_, _) => HelpService.ShowTopic(info.Topic);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(ok); right.Children.Add(cancel);
        DockPanel.SetDock(right, Dock.Right);
        barDock.Children.Add(right);
        barDock.Children.Add(help);
        bar.Child = barDock;
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);

        var tabs = new TabControl { Margin = new Thickness(12, 12, 12, 6) };
        tabs.Items.Add(new TabItem { Header = L("Allgemein"), Content = GeneralPage() });
        foreach (var (p, title, sec) in new[] { ("Components", "Komponenten", "Components"), ("Tasks", "Tasks", "Tasks"), ("Languages", "Sprachen", "Languages") })
            if (info.Param(p) != null) tabs.Items.Add(new TabItem { Header = title, Content = ListPage(p, sec) });
        if (info.Params.Any(p => ExtraParams.Contains(p.Name))) tabs.Items.Add(new TabItem { Header = L("Zusätzlich"), Content = ExtraPage() });
        root.Children.Add(tabs);
        Content = root;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F1) { HelpService.ShowTopic(info.Topic); e.Handled = true; } };
    }

    private Grid NewFormGrid()
    {
        var g = new Grid { Margin = new Thickness(12) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        return g;
    }

    private void AddRow(Grid g, string label, FrameworkElement control, bool required)
    {
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        int r = g.RowDefinitions.Count - 1;
        var l = new Label { Content = label + (required ? " *" : ""), Target = control, Padding = new Thickness(0, 4, 12, 4), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(l, r);
        control.Margin = new Thickness(0, 3, 0, 3);
        Grid.SetRow(control, r); Grid.SetColumn(control, 1);
        g.Children.Add(l); g.Children.Add(control);
    }

    private FrameworkElement Field(ParamInfo p)
    {
        var value = _entry.Get(p.Name) ?? "";
        if (p.Values.Count > 0)
        {
            var cb = new ComboBox { IsEditable = true, ItemsSource = p.Values, Text = value };
            _getters[p.Name] = () => cb.Text.Trim();
            return cb;
        }
        var tb = new TextBox { Text = value };
        _getters[p.Name] = () => tb.Text;
        if (!FileParams.Contains(p.Name) && !(p.Name.Equals("Filename", StringComparison.OrdinalIgnoreCase) && _section is "Run" or "UninstallRun" or "Icons" or "INI"))
            return tb;
        var btn = new Button { Content = "…", MinWidth = 30, Margin = new Thickness(4, 0, 0, 0), ToolTip = L("Datei auswählen") };
        btn.Click += (_, _) =>
        {
            var f = Ui.PickFile(initialDir: _doc.SourceDirectory);
            if (f == null) return;
            tb.Text = AppState.Settings.UseRelativePaths && !p.Name.Equals("Filename", StringComparison.OrdinalIgnoreCase)
                ? PathUtil.MakeRelative(f, _doc.SourceDirectory) : f;
        };
        var dp = new DockPanel();
        DockPanel.SetDock(btn, Dock.Right);
        dp.Children.Add(btn); dp.Children.Add(tb);
        return dp;
    }

    private UIElement GeneralPage()
    {
        var g = NewFormGrid();
        foreach (var p in _info.Params.Where(p => !ExtraParams.Contains(p.Name) && !ListParams.Contains(p.Name) && !p.Name.Equals("Flags", StringComparison.OrdinalIgnoreCase)))
            AddRow(g, p.Name, Field(p), p.Required);

        if (_info.Flags.Count > 0)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var title = new TextBlock { Text = L("Flags"), Style = (Style)FindResource("GroupTitle") };
            Grid.SetRow(title, g.RowDefinitions.Count - 1); Grid.SetColumnSpan(title, 2);
            g.Children.Add(title);
            var current = _entry.GetList("Flags").Select(f => f.ToLowerInvariant()).ToHashSet();
            var wrap = new UniformGrid3();
            foreach (var f in _info.Flags.OrderBy(f => f))
            {
                var cb = new CheckBox { Content = f, IsChecked = current.Contains(f.ToLowerInvariant()), Margin = new Thickness(0, 2, 12, 2) };
                cb.Checked += (_, _) => UpdateExclusive();
                cb.Unchecked += (_, _) => UpdateExclusive();
                _flagBoxes.Add(cb);
                wrap.Children.Add(cb);
            }
            var unknown = current.Where(c => !_info.Flags.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(wrap, g.RowDefinitions.Count - 1); Grid.SetColumnSpan(wrap, 2);
            g.Children.Add(wrap);
            _getters["Flags"] = () => string.Join(' ', _flagBoxes.Where(c => c.IsChecked == true).Select(c => (string)c.Content).Concat(unknown));
            UpdateExclusive();
        }
        return new ScrollViewer { Content = g, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private void UpdateExclusive()
    {
        var on = _flagBoxes.Where(c => c.IsChecked == true).Select(c => (string)c.Content).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var cb in _flagBoxes)
        {
            var name = (string)cb.Content;
            var group = Exclusive.FirstOrDefault(x => x.Contains(name, StringComparer.OrdinalIgnoreCase));
            cb.IsEnabled = cb.IsChecked == true || group == null || !group.Any(o => !o.Equals(name, StringComparison.OrdinalIgnoreCase) && on.Contains(o));
        }
    }

    private UIElement ListPage(string param, string sourceSection)
    {
        var names = _doc.Model.EntryNames(sourceSection).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var value = _entry.Get(param) ?? "";
        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool simple = parts.All(p => names.Contains(p, StringComparer.OrdinalIgnoreCase));
        var panel = new DockPanel { Margin = new Thickness(12) };
        var manual = new TextBox { Text = simple ? "" : value };
        var manualPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        manualPanel.Children.Add(new TextBlock { Text = L("Manueller Listeneintrag (Ausdruck mit and/or/not; ersetzt die Auswahl oben):"), Foreground = (Brush)FindResource("MutedTextBrush"), Margin = new Thickness(0, 0, 0, 4) });
        manualPanel.Children.Add(manual);
        DockPanel.SetDock(manualPanel, Dock.Bottom);
        panel.Children.Add(manualPanel);
        var list = new ListBox { BorderBrush = (Brush)FindResource("LineBrush") };
        var boxes = names.Select(n => new CheckBox { Content = n, IsChecked = simple && parts.Contains(n, StringComparer.OrdinalIgnoreCase), Margin = new Thickness(2) }).ToList();
        foreach (var b in boxes) list.Items.Add(b);
        if (names.Count == 0)
            list.Items.Add(new TextBlock { Text = LF("Im Skript gibt es noch keine Einträge in [{0}].", sourceSection), Foreground = (Brush)FindResource("MutedTextBrush"), Margin = new Thickness(4) });
        panel.Children.Add(list);
        _getters[param] = () => manual.Text.Trim().Length > 0 ? manual.Text.Trim() : string.Join(' ', boxes.Where(b => b.IsChecked == true).Select(b => (string)b.Content));
        return panel;
    }

    private UIElement ExtraPage()
    {
        var g = NewFormGrid();
        foreach (var p in _info.Params.Where(p => ExtraParams.Contains(p.Name)))
        {
            var f = Field(p);
            if (p.Name is "MinVersion" or "OnlyBelowVersion")
            {
                var cb = WindowsVersions.CreateCombo(_entry.Get(p.Name) ?? "");
                _getters[p.Name] = () => WindowsVersions.Parse(cb.Text);
                f = cb;
            }
            var label = p.Name switch
            {
                "MinVersion" => "Mindest-Windows-Version", "OnlyBelowVersion" => "Nur unter Windows-Version", "Permissions" => "Rechte",
                "Attribs" => "Attribute", _ => p.Name,
            };
            AddRow(g, label, f, p.Required);
        }
        return new ScrollViewer { Content = g, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private void Accept()
    {
        var missing = _info.Params.Where(p => p.Required && _getters.TryGetValue(p.Name, out var g) && string.IsNullOrWhiteSpace(g()))
            .Select(p => LF("Bitte einen Wert für „{0}“ eingeben.", p.Name)).ToList();
        if (missing.Count > 0) { Ui.Warn(string.Join("\n", missing), Title); return; }
        foreach (var (name, get) in _getters)
        {
            var v = get();
            if ((_entry.Get(name) ?? "") == v) continue;
            _entry.Set(name, v);
        }
        Result = _entry.ToText();
        DialogResult = true;
    }
}

/// <summary>Einfaches Raster mit drei Spalten für Flag-Checkboxen.</summary>
public sealed class UniformGrid3 : System.Windows.Controls.Primitives.UniformGrid
{
    public UniformGrid3() { Columns = 3; }
}

/// <summary>Meldung in [Messages] bzw. [CustomMessages].</summary>
public static class MessageDialog
{
    public static string? Edit(ScriptDocument doc, string section, string? line)
    {
        var schema = InnoSchema.Instance;
        bool custom = section.Equals("CustomMessages", StringComparison.OrdinalIgnoreCase);
        DirectiveLine.TryParse(line ?? "", out var d);
        var (lang, id) = line != null ? d.SplitKey() : (null, "");
        var f = new FormDialog(custom ? "Eigene Meldung" : "Meldung",
            custom ? L("Eigene Meldung, im Skript über {cm:ID} verwendbar.") : "Ersetzt einen Standardtext von Inno Setup.", 600);
        var ids = custom
            ? doc.Model.LinesOfSection("CustomMessages").Select(l => DirectiveLine.TryParse(l.Text, out var x) ? x.SplitKey().Name : null).OfType<string>().Distinct().ToList()
            : schema.Messages.Select(m => m.Id).ToList();
        var idField = f.AddCombo(L("Meldungs-ID"), ids, id, editable: true, required: true);
        var langField = f.AddCombo(L("Sprache"), new[] { "" }.Concat(doc.Model.EntryNames("Languages")), lang ?? "", editable: true);
        FormField? std = null;
        if (!custom)
        {
            std = f.AddReadOnly("Standardtext", schema.DefaultMessage(id) ?? "", multiline: true);
            ((ComboBox)idField.Control).SelectionChanged += (_, e) =>
            {
                if (e.AddedItems.Count > 0 && e.AddedItems[0] is string s) std.Value = schema.DefaultMessage(s) ?? "";
            };
        }
        var text = f.AddText(L("Text"), line != null ? d.Value : "", multiline: true);
        f.HelpTopic = () => schema.Section(section)?.Topic ?? (custom ? "topic_custommessagessection.htm" : "topic_messagessection.htm");
        f.Validate = () => idField.Value.Contains('=') || idField.Value.Contains(' ') ? L("Die Meldungs-ID darf weder Leerzeichen noch „=“ enthalten.") : null;
        if (!f.ShowDialog()) return null;
        var key = (langField.Value.Trim().Length > 0 ? langField.Value.Trim() + "." : "") + idField.Value.Trim();
        return key + "=" + text.Value.Replace("\r\n", "%n").Replace("\n", "%n");
    }
}

/// <summary>Auswahl einer Windows-Version (Haupt-/Unterversion, Build).</summary>
