using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScriptWorkbench.Core.Generators;
using ScriptWorkbench.Infrastructure;
using ScriptWorkbench.Views;

namespace ScriptWorkbench.Dialogs;

/// <summary>Skript-Assistent: zehn Seiten, links die Schrittliste.</summary>
public sealed class WizardWindow : Window
{
    private readonly WizardData _d = new();
    private readonly List<(string Title, string Hint, FrameworkElement Page, Func<string?> Validate)> _pages = new();
    private readonly ListBox _steps = new();
    private readonly ContentControl _host = new();
    private readonly TextBlock _title = new(), _hint = new();
    private readonly Button _back, _next, _cancel;
    private int _index;
    private CheckBox? _compileNow;

    public WizardData? Result { get; private set; }
    public bool CompileNow => _compileNow?.IsChecked == true;

    public WizardWindow(string? title)
    {
        Ui.ApplyDialogStyle(this);
        Title = title ?? L("Script Wizard");
        Width = 760; Height = 560; ResizeMode = ResizeMode.NoResize;
        BuildPages();

        var root = new DockPanel();
        // Schrittliste links auf Tinte
        var side = new Border { Background = (Brush)FindResource("InkBrush"), Width = 200, BorderBrush = (Brush)FindResource("AmberBrush"), BorderThickness = new Thickness(0, 0, 2, 0) };
        var sideStack = new DockPanel();
        var brand = new TextBlock { Text = L("New Script"), Foreground = Brushes.White, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(18, 18, 12, 14) };
        DockPanel.SetDock(brand, Dock.Top);
        sideStack.Children.Add(brand);
        _steps.Background = Brushes.Transparent;
        _steps.BorderThickness = new Thickness(0);
        _steps.IsHitTestVisible = false;
        _steps.Foreground = new SolidColorBrush(Color.FromRgb(0xAF, 0xC0, 0xCE));
        for (int i = 0; i < _pages.Count; i++)
            _steps.Items.Add(new ListBoxItem { Content = $"{i + 1}.  {_pages[i].Title}", Padding = new Thickness(16, 5, 8, 5) });
        sideStack.Children.Add(_steps);
        side.Child = sideStack;
        DockPanel.SetDock(side, Dock.Left);
        root.Children.Add(side);

        var bar = new Border { Style = (Style)FindResource("ButtonBar") };
        var bp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _back = new Button { Content = L("< Back"), Margin = new Thickness(8, 0, 0, 0) };
        _next = new Button { Content = L("Next >"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
        _cancel = new Button { Content = L("Cancel"), IsCancel = true, Margin = new Thickness(16, 0, 0, 0) };
        _back.Click += (_, _) => Go(_index - 1);
        _next.Click += (_, _) => Next();
        bp.Children.Add(_back); bp.Children.Add(_next); bp.Children.Add(_cancel);
        bar.Child = bp;
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);

        var main = new DockPanel { Margin = new Thickness(26, 20, 26, 12) };
        _title.Style = (Style)FindResource("PageTitle");
        _hint.Style = (Style)FindResource("PageHint");
        DockPanel.SetDock(_title, Dock.Top); DockPanel.SetDock(_hint, Dock.Top);
        main.Children.Add(_title); main.Children.Add(_hint);
        main.Children.Add(new ScrollViewer { Content = _host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        root.Children.Add(main);
        Content = root;
        Go(0);
    }

    // --- Formular-Helfer
    private static Grid Form()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        return g;
    }

    private static void Row(Grid g, string? label, FrameworkElement c)
    {
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        int r = g.RowDefinitions.Count - 1;
        if (label != null)
        {
            var l = new Label { Content = L(label), Target = c, Padding = new Thickness(0, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(l, r); g.Children.Add(l);
        }
        c.Margin = new Thickness(0, 3, 0, 3);
        Grid.SetRow(c, r); Grid.SetColumn(c, 1);
        if (label == null) Grid.SetColumn(c, 1);
        g.Children.Add(c);
    }

    private static TextBox Tb(string v, Action<string> set)
    {
        var t = new TextBox { Text = v };
        t.TextChanged += (_, _) => set(t.Text);
        return t;
    }

    private static CheckBox Cb(string text, bool v, Action<bool> set)
    {
        var c = new CheckBox { Content = text, IsChecked = v };
        c.Click += (_, _) => set(c.IsChecked == true);
        return c;
    }

    private static DockPanel PathBox(TextBox tb, bool folder, string filter = "All files (*.*)|*.*")
    {
        var b = new Button { Content = "…", MinWidth = 30, Margin = new Thickness(4, 0, 0, 0) };
        b.Click += (_, _) => { var p = folder ? Ui.PickFolder() : Ui.PickFile(filter); if (p != null) tb.Text = p; };
        var dp = new DockPanel();
        DockPanel.SetDock(b, Dock.Right);
        dp.Children.Add(b); dp.Children.Add(tb);
        return dp;
    }

    private void BuildPages()
    {
        var d = _d;
        // 1 Willkommen
        var welcome = new StackPanel();
        var empty = Cb(L("Create empty script (the wizard ends here)"), false, v => d.EmptyScript = v);
        welcome.Children.Add(new TextBlock { Text = L("The wizard asks for the most important details and generates a script from them that can then be edited further in all views."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
        welcome.Children.Add(empty);
        _pages.Add((L("Welcome"), L("Create a new script step by step."), welcome, () => null));

        // 2 Applikation
        var g = Form();
        Row(g, L("Application name *"), Tb(d.AppName, v => { d.AppName = v; }));
        Row(g, L("Version *"), Tb(d.AppVersion, v => d.AppVersion = v));
        Row(g, L("Publisher"), Tb(d.AppPublisher, v => d.AppPublisher = v));
        Row(g, L("Website"), Tb(d.AppUrl, v => d.AppUrl = v));
        _pages.Add((L("Application"), L("Name, version and publisher of the application."), g,
            () => d.AppName.Trim().Length == 0 ? L("Please enter a name for the application.") : d.AppVersion.Trim().Length == 0 ? L("Please enter a version.") : null));

        // 3 Ordner
        g = Form();
        var baseCombo = new ComboBox { ItemsSource = new[] { "{autopf}", "{commonpf}", "{localappdata}\\Programs", "{userappdata}", "custom" }, SelectedIndex = 0 };
        var custom = Tb("", v => d.DestBaseCustom = v); custom.IsEnabled = false;
        baseCombo.SelectionChanged += (_, _) => { d.DestBase = (string)baseCombo.SelectedItem; custom.IsEnabled = d.DestBase == "custom"; };
        var dirName = Tb(d.AppDirName, v => d.AppDirName = v);
        Row(g, L("Base folder *"), baseCombo);
        Row(g, L("Custom base folder"), custom);
        Row(g, L("Folder name *"), dirName);
        Row(g, null, Cb(L("User may change the folder"), d.AllowDirChange, v => d.AllowDirChange = v));
        Row(g, null, Cb(L("The application does not need its own folder"), d.NoAppDir, v => { d.NoAppDir = v; dirName.IsEnabled = !v; baseCombo.IsEnabled = !v; }));
        _pages.Add((L("Folder"), L("Where will the application be installed?"), g,
            () => !d.NoAppDir && d.AppDirName.Trim().Length == 0 ? L("Please enter a folder name.") :
                  !d.NoAppDir && d.DestBase == "custom" && d.DestBaseCustom.Trim().Length == 0 ? L("Please specify your own base folder.") : null));

        // 4 Dateien
        var files = new DockPanel();
        var fg = Form();
        var mainExe = Tb("", v => d.MainExe = v);
        Row(fg, L("Main program *"), PathBox(mainExe, false, "Programs (*.exe)|*.exe|All files (*.*)|*.*"));
        Row(fg, null, Cb(L("The application has no main program"), d.NoMainExe, v => { d.NoMainExe = v; mainExe.IsEnabled = !v; }));
        Row(fg, null, Cb(L("Launch application after installation"), d.RunAfterInstall, v => d.RunAfterInstall = v));
        DockPanel.SetDock(fg, Dock.Top);
        files.Children.Add(fg);
        var list = new ListBox { Height = 150, Margin = new Thickness(0, 6, 0, 0), BorderBrush = (Brush)FindResource("LineBrush") };
        void RefreshList() { list.Items.Clear(); foreach (var f in d.OtherFiles) list.Items.Add($"{(f.IsFolder ? L("Folder") : L("File"))}: {f.Source}  →  {f.DestDir}{(f.Recursive ? L("  (with subfolders)") : "")}"); }
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        Button Btn(string t, Action a) { var b = new Button { Content = t, Margin = new Thickness(0, 0, 6, 0) }; b.Click += (_, _) => a(); btns.Children.Add(b); return b; }
        Btn(L("Files …"), () => { foreach (var f in Ui.PickFiles()) d.OtherFiles.Add(new WizardFileItem { Source = f }); RefreshList(); });
        Btn(L("Folder …"), () =>
        {
            var p = Ui.PickFolder(); if (p == null) return;
            bool rec = Directory.EnumerateDirectories(p).Any() && Ui.Ask(L("Include subfolders as well?"));
            d.OtherFiles.Add(new WizardFileItem { Source = p, IsFolder = true, Recursive = rec, DestDir = "{app}" });
            RefreshList();
        });
        Btn(L("Edit …"), () =>
        {
            if (list.SelectedIndex < 0) return;
            var it = d.OtherFiles[list.SelectedIndex];
            var f = new FormDialog(L("Edit Entry"), it.Source);
            var dest = f.AddCombo(L("Destination Folder"), ["{app}", "{app}\\" + Path.GetFileName(it.Source.TrimEnd('\\')), "{commonappdata}", "{userappdata}"], it.DestDir);
            var rec = it.IsFolder ? f.AddCheck(L("Include subfolders"), it.Recursive) : null;
            if (!f.ShowDialog()) return;
            it.DestDir = dest.Value; if (rec != null) it.Recursive = rec.Checked;
            RefreshList();
        });
        Btn(L("Remove"), () => { if (list.SelectedIndex >= 0) { d.OtherFiles.RemoveAt(list.SelectedIndex); RefreshList(); } });
        var lbl = new TextBlock { Text = L("Additional files and folders"), Style = (Style)FindResource("GroupTitle") };
        DockPanel.SetDock(lbl, Dock.Top); files.Children.Add(lbl);
        DockPanel.SetDock(btns, Dock.Bottom); files.Children.Add(btns);
        files.Children.Add(list);
        _pages.Add((L("Files"), L("The main program and all other files of the application."), files,
            () => !d.NoMainExe && d.MainExe.Trim().Length == 0 ? L("Please select the main program or check “no main program”.") : null));

        // 5 Verknüpfungen
        g = Form();
        Row(g, L("Start menu folder *"), Tb(d.GroupName, v => d.GroupName = v));
        Row(g, null, Cb(L("User may change the Start menu folder"), d.AllowGroupChange, v => d.AllowGroupChange = v));
        Row(g, null, Cb(L("User may disable the Start menu folder"), d.AllowNoIcons, v => d.AllowNoIcons = v));
        Row(g, null, Cb(L("Website shortcut in the Start menu"), d.InternetShortcut, v => d.InternetShortcut = v));
        Row(g, null, Cb(L("Uninstall shortcut in the Start menu"), d.UninstallIcon, v => d.UninstallIcon = v));
        Row(g, null, Cb(L("Offer desktop shortcut"), d.DesktopIcon, v => d.DesktopIcon = v));
        _pages.Add((L("Shortcuts"), L("Entries in the Start menu and on the desktop."), g,
            () => d.GroupName.Trim().Length == 0 ? L("Please enter a name for the Start menu folder.") : null));

        // 6 Dokumentation
        g = Form();
        Row(g, L("License file"), PathBox(Tb("", v => d.LicenseFile = v), false, "Text/RTF (*.txt;*.rtf)|*.txt;*.rtf|All files (*.*)|*.*"));
        Row(g, L("Info before installation"), PathBox(Tb("", v => d.InfoBeforeFile = v), false, "Text/RTF (*.txt;*.rtf)|*.txt;*.rtf|All files (*.*)|*.*"));
        Row(g, L("Info after installation"), PathBox(Tb("", v => d.InfoAfterFile = v), false, "Text/RTF (*.txt;*.rtf)|*.txt;*.rtf|All files (*.*)|*.*"));
        _pages.Add((L("Documentation"), L("Texts that Setup shows before or after installation (optional)."), g, () => null));

        // 7 Installationsmodus
        g = Form();
        var priv = new ComboBox { ItemsSource = new[] { L("Administrator (all users)"), L("Current user") }, SelectedIndex = 0 };
        priv.SelectionChanged += (_, _) => d.PrivilegesRequired = priv.SelectedIndex == 0 ? "admin" : "lowest";
        Row(g, L("Install for"), priv);
        Row(g, null, Cb(L("User may choose at startup"), d.AllowPrivilegesOverride, v => d.AllowPrivilegesOverride = v));
        _pages.Add((L("Installation mode"), L("With which privileges does Setup install?"), g, () => null));

        // 8 Sprachen
        var langPanel = new DockPanel();
        var langList = new ListBox { BorderBrush = (Brush)FindResource("LineBrush"), Height = 260 };
        var langs = AppState.Installation != null ? LanguageFiles.All(AppState.Installation) : [new WizardLanguage { Name = "english", MessagesFile = "compiler:Default.isl" }];
        var boxes = langs.Select(l => new CheckBox { Content = $"{l.Name}  ({l.MessagesFile})", Tag = l, IsChecked = l.Name == "english" || (l.Name == "german" && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de"), Margin = new Thickness(2) }).ToList();
        foreach (var b in boxes) langList.Items.Add(b);
        var lb = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var all = new Button { Content = L("All"), Margin = new Thickness(0, 0, 6, 0) }; all.Click += (_, _) => boxes.ForEach(b => b.IsChecked = true);
        var none = new Button { Content = L("None") }; none.Click += (_, _) => boxes.ForEach(b => b.IsChecked = false);
        lb.Children.Add(all); lb.Children.Add(none);
        DockPanel.SetDock(lb, Dock.Bottom);
        langPanel.Children.Add(lb); langPanel.Children.Add(langList);
        _pages.Add((L("Languages"), L("Languages that Setup offers. At least one is required."), langPanel, () =>
        {
            d.Languages = boxes.Where(b => b.IsChecked == true).Select(b => (WizardLanguage)b.Tag).ToList();
            return d.Languages.Count == 0 ? L("Please select at least one language.") : null;
        }));

        // 9 Compiler
        g = Form();
        Row(g, L("Output folder"), PathBox(Tb("", v => d.OutputDir = v), true));
        Row(g, L("Setup file name"), Tb(d.OutputBaseFilename, v => d.OutputBaseFilename = v));
        Row(g, L("Setup icon"), PathBox(Tb("", v => d.SetupIconFile = v), false, "Icons (*.ico)|*.ico"));
        var pw = new PasswordBox { MinHeight = 24 };
        pw.PasswordChanged += (_, _) => d.Password = pw.Password;
        Row(g, L("Password"), pw);
        Row(g, null, Cb(L("Encrypt files (requires a password)"), d.Encryption, v => d.Encryption = v));
        _pages.Add((L("Compiler"), L("Where and under what name will Setup be created?"), g,
            () => d.Encryption && d.Password.Length == 0 ? L("A password is required for encryption.") : null));

        // 10 Präprozessor
        var isppPanel = new StackPanel();
        isppPanel.Children.Add(Cb(L("Use #define constants for name, version, publisher, website and program"), d.UseDefines, v => d.UseDefines = v));
        isppPanel.Children.Add(new TextBlock { Text = L("The values then appear once at the top of the script and are inserted everywhere via {#Name}."), Style = (Style)FindResource("PageHint"), Margin = new Thickness(22, 4, 0, 0) });
        _pages.Add((L("Preprocessor"), L("Settings for the Inno Setup Preprocessor (ISPP)."), isppPanel, () => null));

        // 11 Fertig
        var fin = new StackPanel();
        fin.Children.Add(new TextBlock { Text = L("The wizard has all the details. “Finish” creates the script in a new tab."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        _compileNow = new CheckBox { Content = L("Then save the script and compile it right away") };
        fin.Children.Add(_compileNow);
        _pages.Add((L("Done"), L("The script will be generated now."), fin, () => null));
    }

    private void Go(int i)
    {
        if (i < 0 || i >= _pages.Count) return;
        _index = i;
        var p = _pages[i];
        _title.Text = p.Title;
        _hint.Text = p.Hint;
        _host.Content = p.Page;
        _steps.SelectedIndex = i;
        foreach (ListBoxItem it in _steps.Items)
        {
            int k = _steps.Items.IndexOf(it);
            it.Foreground = k == i ? (Brush)FindResource("AmberBrush") : k < i ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x8A, 0x9B, 0xAA));
            it.FontWeight = k == i ? FontWeights.SemiBold : FontWeights.Normal;
            it.Background = Brushes.Transparent;
        }
        _back.IsEnabled = i > 0;
        _next.Content = i == _pages.Count - 1 || (i == 0 && _d.EmptyScript) ? L("Finish") : L("Next >");
    }

    private void Next()
    {
        if (_pages[_index].Validate() is { } msg) { Ui.Warn(msg, Title); return; }
        if (_index == _pages.Count - 1 || (_index == 0 && _d.EmptyScript))
        {
            if (_d.AppDirName == "My Application" && _d.AppName != "My Application") _d.AppDirName = _d.AppName;
            Result = _d;
            DialogResult = true;
            return;
        }
        // Ordner- und Gruppenname folgen dem Namen, solange der Benutzer sie nicht geändert hat
        if (_index == 1)
            foreach (var tb in FindTextBoxes(_pages[2].Page).Concat(FindTextBoxes(_pages[4].Page)))
                if (tb.Text == "My Application") tb.Text = _d.AppName;
        Go(_index + 1);
        _next.Content = _index == _pages.Count - 1 ? L("Finish") : L("Next >");
    }

    private static IEnumerable<TextBox> FindTextBoxes(DependencyObject root)
    {
        foreach (var c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (c is TextBox t) yield return t;
            foreach (var x in FindTextBoxes(c)) yield return x;
        }
    }
}
