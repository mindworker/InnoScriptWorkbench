using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ScriptWorkbench.Documents;
using ScriptWorkbench.Infrastructure;
using ScriptWorkbench.Views;

namespace ScriptWorkbench.Dialogs;

/// <summary>
/// Setup-Optionen als modales Fenster: Baum links, Formularseite rechts.
/// Bearbeitet wird eine Arbeitskopie; OK und Übernehmen schreiben die Änderungen als einen Undo-Schritt ins Skript.
/// </summary>
public sealed class SetupOptionsWindow : Window
{
    private static readonly (string Key, string Glyph, string[] Children)[] Tree =
    [
        ("applicationdetails", Glyphs.Info, ["versioninformation", "applicationdirectory", "startmenufolder", "userinformation", "applicationsinuse", "uninstallation"]),
        ("appearance", Glyphs.Wizard, ["installationpages"]),
        ("LangOptions", Glyphs.Language, []),
        ("systemrequirements", Glyphs.Check, []),
        ("compilersettings", Glyphs.Compile, ["security", "compression", "diskspanning"]),
        ("obsolete", Glyphs.Warning, []),
    ];

    private static readonly Dictionary<string, string> ChildGlyphs = new()
    {
        ["versioninformation"] = Glyphs.Properties, ["applicationdirectory"] = Glyphs.Folder, ["startmenufolder"] = Glyphs.Shortcut,
        ["userinformation"] = Glyphs.Properties, ["applicationsinuse"] = Glyphs.Run, ["uninstallation"] = Glyphs.Delete,
        ["installationpages"] = Glyphs.Script, ["security"] = Glyphs.Sign, ["compression"] = Glyphs.Package, ["diskspanning"] = Glyphs.Database,
    };

    private static string _lastPage = "applicationdetails";

    private readonly ScriptDocument _doc;
    private readonly ScriptDocument _work;
    private readonly SetupOptionsView _setup, _lang;
    private readonly TreeView _tree = new();
    private readonly ContentControl _host = new();
    private readonly Button _apply;
    private string _applied;

    public SetupOptionsWindow(ScriptDocument doc, string? page)
    {
        _doc = doc;
        _work = ScriptDocument.Shadow(doc);
        _applied = _work.Text;
        _setup = new SetupOptionsView(_work, "Setup", embedded: true);
        _lang = new SetupOptionsView(_work, "LangOptions", embedded: true);

        Ui.ApplyDialogStyle(this);
        Title = LF("Setup-Optionen – {0}", doc.DisplayName);
        Width = 1000; Height = 680; MinWidth = 820; MinHeight = 480;
        ResizeMode = ResizeMode.CanResizeWithGrip;

        var root = new DockPanel();
        var bar = new Border { Style = (Style)FindResource("ButtonBar") };
        var bp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        Button B(string text, Action a, bool def = false, bool cancel = false)
        {
            var b = new Button { Content = text, Margin = new Thickness(8, 0, 0, 0), IsDefault = def, IsCancel = cancel };
            b.Click += (_, _) => a();
            bp.Children.Add(b);
            return b;
        }
        var ok = B(L("OK"), () => { CommitFocus(); Apply(); DialogResult = true; }, def: true);
        B(L("Abbrechen"), () => DialogResult = false, cancel: true);
        _apply = B(L("Übernehmen"), () => { CommitFocus(); Apply(); });
        B(L("Hilfe"), ShowHelp);
        _apply.IsEnabled = false;
        bar.Child = bp;
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);

        _tree.Width = 250;
        _tree.Padding = new Thickness(4, 8, 4, 8);
        _tree.BorderThickness = new Thickness(0, 0, 1, 0);
        _tree.BorderBrush = (Brush)FindResource("LineBrush");
        _tree.Background = Brushes.White;
        foreach (var (key, glyph, children) in Tree)
        {
            var n = Node(key, glyph);
            foreach (var c in children) n.Items.Add(Node(c, ChildGlyphs.GetValueOrDefault(c, Glyphs.Properties)));
            n.IsExpanded = true;
            _tree.Items.Add(n);
        }
        _tree.SelectedItemChanged += (_, e) => { if (e.NewValue is TreeViewItem { Tag: string k }) ShowPage(k); };
        DockPanel.SetDock(_tree, Dock.Left);
        root.Children.Add(_tree);
        root.Children.Add(_host);
        Content = root;

        _work.Editor.Document.TextChanged += (_, _) => _apply.IsEnabled = _work.Text != _applied;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F1 && !e.Handled) { ShowHelp(); e.Handled = true; } };
        Loaded += (_, _) => Select(page ?? _lastPage);
    }

    /// <summary>Öffnet den Dialog; <paramref name="key"/> ist "Setup", "Setup:&lt;Kategorie&gt;" oder "LangOptions".</summary>
    public static bool Show(Window owner, ScriptDocument doc, string key)
    {
        string? page = key.Equals("LangOptions", StringComparison.OrdinalIgnoreCase) ? "LangOptions"
            : key.StartsWith("Setup:", StringComparison.OrdinalIgnoreCase) ? key[6..] : null;
        new SetupOptionsWindow(doc, page) { Owner = owner }.ShowDialog();
        return true;
    }

    private TreeViewItem Node(string key, string glyph)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        sp.Children.Add(Glyphs.Icon(glyph, 15, (Brush)FindResource("SlateBrush")));
        sp.Children.Add(new TextBlock { Text = key == "LangOptions" ? "Sprachoptionen" : SetupOptionsView.CategoryTitle(key), Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var it = new TreeViewItem { Header = sp, Tag = key, Padding = new Thickness(2, 2, 6, 2) };
        System.Windows.Automation.AutomationProperties.SetName(it, key == "LangOptions" ? "Sprachoptionen" : SetupOptionsView.CategoryTitle(key));
        return it;
    }

    private void Select(string key)
    {
        foreach (var it in All(_tree.Items))
            if (string.Equals((string)it.Tag, key, StringComparison.OrdinalIgnoreCase)) { it.IsSelected = true; it.BringIntoView(); return; }
        if (_tree.Items.Count > 0) ((TreeViewItem)_tree.Items[0]).IsSelected = true;
    }

    private static IEnumerable<TreeViewItem> All(ItemCollection items)
    {
        foreach (TreeViewItem i in items) { yield return i; foreach (var c in All(i.Items)) yield return c; }
    }

    internal void ShowPage(string key)
    {
        CommitFocus();
        _lastPage = key;
        if (key == "LangOptions") { _lang.Refresh(); _host.Content = _lang; }
        else { _setup.SelectCategory(key); _host.Content = _setup; }
    }

    /// <summary>Feld mit Fokus übernehmen (Textfelder schreiben beim Verlassen).</summary>
    private void CommitFocus()
    {
        if (Keyboard.FocusedElement is TextBox or ComboBox || (Keyboard.FocusedElement is DependencyObject d && _host.IsAncestorOf(d)))
            _tree.Focus();
    }

    private void Apply()
    {
        if (_work.Text == _applied) return;
        _doc.ReplaceTextMinimal(_work.Text);
        _applied = _work.Text;
        _apply.IsEnabled = false;
    }

    private void ShowHelp()
    {
        var view = _host.Content as SetupOptionsView;
        HelpService.ShowTopic(view?.FocusedTopic ?? (view == _lang ? "topic_langoptionssection.htm" : "topic_setupsection.htm"));
    }
}
