using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using K = System.Windows.Input.Key;
using System.Windows.Media;
using ScriptWorkbench.Core.Generators;
using ScriptWorkbench.Core.IO;
using ScriptWorkbench.Core.Schema;
using ScriptWorkbench.Documents;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench.Views;

/// <summary>Formularseiten für [Setup] (nach den Kategorien der Inno-Setup-Hilfe) und [LangOptions].</summary>
public sealed class SetupOptionsView : DockPanel, IScriptView
{
    public static readonly (string Id, string Title)[] Categories =
    [
        ("applicationdetails", "Applikations-Details"), ("versioninformation", "Versions-Information"),
        ("applicationdirectory", L("Applikations-Ordner")), ("startmenufolder", L("Startmenü-Ordner")),
        ("installationpages", "Installations-Seiten"), ("userinformation", "Benutzer-Information"),
        ("appearance", "Erscheinungsbild"), ("uninstallation", "Deinstallation"), ("applicationsinuse", "Laufende Anwendungen"),
        ("systemrequirements", "Systemanforderungen"), ("security", L("Sicherheit und Signatur")), ("compilersettings", "Compiler-Einstellungen"),
        ("compression", "Kompression"), ("diskspanning", L("Disk-Stückelung")), ("obsolete", L("Überholte Direktiven")),
    ];

    public static Action? ConfigureSignTools { get; set; }

    private readonly ScriptDocument _doc;
    private readonly ListBox _nav = new();
    private readonly ContentControl _page = new();
    private readonly Dictionary<string, (FrameworkElement Control, Action<string> Set)> _fields = new(StringComparer.OrdinalIgnoreCase);
    private bool _loading;
    private readonly bool _lang;

    public string Key { get; }
    private string TargetSection => _lang ? "LangOptions" : "Setup";

    public SetupOptionsView(ScriptDocument doc, string key, bool embedded = false)
    {
        _doc = doc;
        _lang = key.Equals("LangOptions", StringComparison.OrdinalIgnoreCase);
        Key = _lang ? "LangOptions" : "Setup";
        Background = (Brush)Application.Current.FindResource("PaperBrush");
        if (!_lang && !embedded)
        {
            _nav.Width = 210;
            _nav.BorderThickness = new Thickness(0, 0, 1, 0);
            _nav.BorderBrush = (Brush)Application.Current.FindResource("LineBrush");
            _nav.Background = Brushes.White;
            _nav.Padding = new Thickness(0, 6, 0, 6);
            foreach (var (id, title) in Categories)
                _nav.Items.Add(new ListBoxItem { Content = title, Tag = id, Padding = new Thickness(12, 5, 8, 5) });
            _nav.SelectionChanged += (_, _) => { if (_nav.SelectedItem is ListBoxItem it) BuildPage((string)it.Tag); };
            DockPanel.SetDock(_nav, Dock.Left);
            Children.Add(_nav);
        }
        Children.Add(new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        if (_lang) BuildLangPage(); else if (embedded) BuildPage(Categories[0].Id); else _nav.SelectedIndex = 0;
    }

    /// <summary>Hilfethema des Felds mit dem Fokus (für den Hilfe-Knopf im Dialog).</summary>
    public string? FocusedTopic => _focusedTopic;

    public void SelectCategory(string id)
    {
        if (_nav.Items.Count == 0) { if (!_lang) BuildPage(id); return; }
        foreach (ListBoxItem it in _nav.Items) if (string.Equals((string)it.Tag, id, StringComparison.OrdinalIgnoreCase)) { _nav.SelectedItem = it; return; }
    }

    public static string CategoryTitle(string id) => L(Categories.FirstOrDefault(c => c.Id == id).Title ?? id);

    // --- Seitenaufbau
    private Grid StartPage(string title, string hint, out StackPanel outer)
    {
        _fields.Clear();
        outer = new StackPanel { Margin = new Thickness(24, 18, 24, 24), MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left };
        outer.Children.Add(new TextBlock { Text = L(title), Style = (Style)Application.Current.FindResource("PageTitle") });
        outer.Children.Add(new TextBlock { Text = L(hint), Style = (Style)Application.Current.FindResource("PageHint") });
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        outer.Children.Add(g);
        _page.Content = outer;
        return g;
    }

    private void BuildPage(string category)
    {
        var schema = InnoSchema.Instance;
        var cat = schema.SetupCategories.FirstOrDefault(c => c.Id == category);
        var g = StartPage(CategoryTitle(category),
            category == "obsolete"
                ? L("Diese Direktiven werden von Inno Setup 7 nicht mehr unterstützt. Werte hier entfernen oder durch die neuen Direktiven ersetzen.")
                : L("Ein leeres Feld entfernt die Direktive aus dem Skript; dann gilt der Standardwert von Inno Setup. F1 öffnet die Hilfe zum Feld."),
            out _);
        if (cat == null) return;
        foreach (var name in cat.Directives.OrderBy(n => n))
        {
            var d = schema.Directive(name);
            if (d == null) continue;
            AddDirectiveRow(g, d);
        }
        Refresh();
    }

    private void BuildLangPage()
    {
        var g = StartPage("Sprachoptionen", L("Einstellungen in [LangOptions]. Gelten für alle Sprachen, sofern kein Präfix wie „german.“ verwendet wird."), out _);
        foreach (var name in InnoSchema.Instance.LangOptions)
        {
            var kind = name.EndsWith("Size") || name.EndsWith("ID") || name.EndsWith("CodePage") || name.Contains("Scale") ? "int" : name == "RightToLeft" ? "bool" : "text";
            AddDirectiveRow(g, new DirectiveInfo { Name = name, Kind = kind, Values = kind == "bool" ? ["yes", "no"] : [], Topic = "topic_langoptionssection.htm" });
        }
        Refresh();
    }

    private void AddDirectiveRow(Grid g, DirectiveInfo d)
    {
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        int r = g.RowDefinitions.Count - 1;
        var label = new TextBlock
        {
            Text = d.Name + (d.Required ? " *" : ""), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 12, 4),
            Foreground = d.Obsolete ? (Brush)Application.Current.FindResource("MutedTextBrush") : (Brush)Application.Current.FindResource("InkBrush"),
            ToolTip = d.Default.Length > 0 ? $"Standard: {d.Default}" : null,
        };
        Grid.SetRow(label, r);
        g.Children.Add(label);

        FrameworkElement control;
        Action<string> set;
        if (d.Name is "MinVersion" or "OnlyBelowVersion")
        {
            var std = "(" + L("Standard") + ")";
            var cb = WindowsVersions.CreateCombo("", std);
            cb.Margin = new Thickness(0, 3, 0, 3);
            set = v => cb.Text = v.Length == 0 ? std : WindowsVersions.Format(v);
            string Get() => cb.Text == std ? "" : WindowsVersions.Parse(cb.Text);
            cb.SelectionChanged += (_, _) =>
            {
                if (_loading || cb.SelectedItem is not string s) return;
                Commit(d.Name, s == std ? "" : WindowsVersions.Parse(s));
            };
            cb.LostKeyboardFocus += (_, _) => { if (!_loading) Commit(d.Name, Get()); };
            control = cb;
        }
        else if (d.Kind == "bool" || (d.Kind == "enum" && d.Values.Count > 0))
        {
            bool isBool = d.IsPureBool;
            var cb = new ComboBox { IsEditable = !isBool, Margin = new Thickness(0, 3, 0, 3) };
            var defText = d.Default.Trim('(', ')') is "blank" or "" ? "" : d.Default;
            var std = "(" + L("Standard") + (defText.Length > 0 ? ": " + defText : "") + ")";
            cb.Items.Add(std);
            foreach (var v in isBool ? ["ja", "nein"] : d.Values) cb.Items.Add(v);
            set = v =>
            {
                if (isBool) cb.SelectedIndex = v.Length == 0 ? 0 : Core.Validation.ScriptValidator.IsBool(v) && v.ToLowerInvariant() is "yes" or "true" or "1" ? 1 : 2;
                else if (v.Length == 0) cb.SelectedIndex = 0;
                else cb.Text = v;
            };
            string Get() => isBool
                ? cb.SelectedIndex switch { 1 => AppState.Settings.FormatBool(true), 2 => AppState.Settings.FormatBool(false), _ => "" }
                : cb.SelectedIndex == 0 || cb.Text == std ? "" : cb.Text.Trim();
            cb.SelectionChanged += (_, _) => { if (!_loading && (isBool || cb.SelectedItem != null)) Commit(d.Name, Get()); };
            cb.LostKeyboardFocus += (_, _) => { if (!_loading && !isBool) Commit(d.Name, Get()); };
            control = cb;
        }
        else
        {
            var tb = new TextBox { Margin = new Thickness(0, 3, 0, 3) };
            set = v => tb.Text = v;
            tb.LostKeyboardFocus += (_, _) => { if (!_loading) Commit(d.Name, tb.Text); };
            tb.KeyDown += (_, e) => { if (e.Key == K.Enter) Commit(d.Name, tb.Text); };
            if (d.Kind == "int") tb.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsDigit);
            control = tb;
        }
        control.GotKeyboardFocus += (_, _) => _focusedTopic = d.Topic;
        control.PreviewKeyDown += (_, e) => { if (e.Key == K.F1) { HelpService.ShowTopic(d.Topic); e.Handled = true; } };
        Grid.SetRow(control, r); Grid.SetColumn(control, 1);
        g.Children.Add(control);
        _fields[d.Name] = (control, set);

        var extra = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 0) };
        if ((d.Kind is "file" or "dir") && control is TextBox ptb)
        {
            var b = SmallButton("…", d.Kind == "dir" ? "Ordner auswählen" : "Datei auswählen");
            b.Click += (_, _) =>
            {
                var p = d.Kind == "dir" ? Ui.PickFolder(_doc.SourceDirectory) : Ui.PickFile(initialDir: _doc.SourceDirectory);
                if (p == null) return;
                ptb.Text = AppState.Settings.UseRelativePaths ? PathUtil.MakeRelative(p, _doc.Directory) : p;
                Commit(d.Name, ptb.Text);
            };
            extra.Children.Add(b);
        }
        if (d.Name.Equals("AppId", StringComparison.OrdinalIgnoreCase) && control is TextBox idTb)
        {
            var b = SmallButton(L("GUID erzeugen"), "Neue AppId erzeugen");
            b.Click += (_, _) =>
            {
                if (idTb.Text.Trim().Length > 0 && !Ui.Ask(L("Es ist bereits eine AppId gesetzt. Eine neue AppId lässt Setup die Anwendung als andere Anwendung behandeln.\n\nTrotzdem ersetzen?"))) return;
                idTb.Text = HelperGenerators.NewGuidAppId();
                Commit("AppId", idTb.Text);
            };
            extra.Children.Add(b);
        }
        if (d.Name.Equals("SignTool", StringComparison.OrdinalIgnoreCase) && ConfigureSignTools != null)
        {
            var b = SmallButton(L("Sign-Tools …"), "Sign-Tools konfigurieren");
            b.Click += (_, _) => ConfigureSignTools();
            extra.Children.Add(b);
        }
        var help = SmallButton("?", L("Hilfe zu ") + d.Name);
        help.Click += (_, _) => HelpService.ShowTopic(d.Topic);
        extra.Children.Add(help);
        Grid.SetRow(extra, r); Grid.SetColumn(extra, 2);
        g.Children.Add(extra);
    }

    private string? _focusedTopic;

    private static Button SmallButton(string text, string tip)
    {
        text = L(text); tip = L(tip);
        var b = new Button { Content = text, ToolTip = tip, MinWidth = 28, MinHeight = 24, Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 3, 4, 3) };
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        return b;
    }

    private void Commit(string name, string value)
    {
        var current = _doc.Model.GetDirective(TargetSection, name) ?? "";
        value = value.Trim();
        if (current == value) return;
        var ed = _doc.BeginEdit();
        ed.SetDirective(TargetSection, name, value.Length == 0 ? null : value);
        _loading = true;
        try { _doc.Apply(ed); } finally { _loading = false; }
    }

    public void Refresh()
    {
        _loading = true;
        try
        {
            var m = _doc.Model;
            foreach (var (name, (control, set)) in _fields)
            {
                if (control.IsKeyboardFocusWithin) continue;
                set(m.GetDirective(TargetSection, name) ?? "");
            }
        }
        finally { _loading = false; }
    }
}
