using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScriptWorkbench.Core.Settings;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench.Dialogs;

public enum NewProjectChoice { Empty, Simple, Template, Recent }

/// <summary>Auswahl: leeres Skript, einfaches Skript (optional mit Assistent) oder Vorlage.</summary>
public sealed class NewProjectDialog : Window
{
    private readonly ListBox _kinds = new();
    private readonly ListBox _templates = new();
    private readonly ListBox _recent = new();
    private readonly CheckBox _wizard = new() { Content = L("Mit dem Skript-Assistenten erstellen"), IsChecked = true };
    private readonly TextBlock _desc = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };

    public NewProjectChoice Choice { get; private set; }
    public bool UseWizard => _wizard.IsChecked == true;
    public string? TemplatePath { get; private set; }

    public NewProjectDialog()
    {
        Ui.ApplyDialogStyle(this);
        Title = L("Neues Setup-Projekt");
        Width = 640; Height = 440; ResizeMode = ResizeMode.NoResize;
        var S = AppState.Settings;

        var root = new DockPanel();
        var band = new Border { Style = (Style)FindResource("DialogBand") };
        var bs = new StackPanel();
        bs.Children.Add(new TextBlock { Text = L("Neues Setup-Projekt"), Style = (Style)FindResource("DialogBandTitle") });
        bs.Children.Add(new TextBlock { Text = L("Womit soll das neue Skript beginnen?"), Style = (Style)FindResource("DialogBandText") });
        band.Child = bs;
        DockPanel.SetDock(band, Dock.Top);
        root.Children.Add(band);

        var bar = new Border { Style = (Style)FindResource("ButtonBar") };
        var bd = new DockPanel();
        var opts = new StackPanel();
        var dontShow = new CheckBox { Content = L("Diesen Dialog beim Start nicht anzeigen"), IsChecked = !S.ShowNewProjectDialog };
        var openLast = new CheckBox { Content = L("Beim Start stattdessen das zuletzt geöffnete Skript öffnen"), IsChecked = S.Startup == StartupAction.OpenLastScript };
        opts.Children.Add(dontShow); opts.Children.Add(openLast);
        var ok = new Button { Content = L("Erstellen"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
        var cancel = new Button { Content = L("Abbrechen"), IsCancel = true, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(ok); right.Children.Add(cancel);
        DockPanel.SetDock(right, Dock.Right);
        bd.Children.Add(right); bd.Children.Add(opts);
        bar.Child = bd;
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);

        var body = new Grid { Margin = new Thickness(16) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _kinds.BorderBrush = (Brush)FindResource("LineBrush");
        foreach (var (text, glyph) in new[] { ("Leeres Skript", Glyphs.New), ("Einfaches Skript", Glyphs.Wizard), ("Vorlagen", Glyphs.Folder), ("Zuletzt geöffnet", Glyphs.Open) })
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 6, 4, 6) };
            sp.Children.Add(Glyphs.Icon(glyph, 18));
            sp.Children.Add(new TextBlock { Text = L(text), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 13 });
            _kinds.Items.Add(new ListBoxItem { Content = sp });
        }
        body.Children.Add(_kinds);
        var detail = new DockPanel { Margin = new Thickness(16, 0, 0, 0) };
        DockPanel.SetDock(_desc, Dock.Top);
        detail.Children.Add(_desc);
        DockPanel.SetDock(_wizard, Dock.Top);
        detail.Children.Add(_wizard);
        _templates.BorderBrush = (Brush)FindResource("LineBrush");
        _recent.BorderBrush = (Brush)FindResource("LineBrush");
        var both = new Grid();
        both.Children.Add(_templates); both.Children.Add(_recent);
        detail.Children.Add(both);
        Grid.SetColumn(detail, 1);
        body.Children.Add(detail);
        root.Children.Add(body);
        Content = root;

        foreach (var dir in S.TemplateFolders.Where(Directory.Exists))
            foreach (var f in Directory.GetFiles(dir, "*.iss"))
                _templates.Items.Add(new ListBoxItem { Content = Path.GetFileNameWithoutExtension(f), Tag = f, ToolTip = f });
        if (AppState.Installation is { } inst && Directory.Exists(inst.ExamplesDirectory))
            foreach (var f in Directory.GetFiles(inst.ExamplesDirectory, "*.iss"))
                _templates.Items.Add(new ListBoxItem { Content = L("Beispiel: ") + Path.GetFileNameWithoutExtension(f), Tag = f, ToolTip = f });

        foreach (var f in S.RecentFiles.Where(File.Exists))
            _recent.Items.Add(new ListBoxItem { Content = Path.GetFileName(f), Tag = f, ToolTip = f });
        _recent.MouseDoubleClick += (_, _) => Accept();
        _kinds.SelectionChanged += (_, _) => UpdateDetail();
        _kinds.SelectedIndex = 1;
        _kinds.MouseDoubleClick += (_, _) => Accept();
        _templates.MouseDoubleClick += (_, _) => Accept();
        ok.Click += (_, _) => Accept();
        Closed += (_, _) =>
        {
            S.ShowNewProjectDialog = dontShow.IsChecked != true;
            if (openLast.IsChecked == true) S.Startup = StartupAction.OpenLastScript;
            else if (S.Startup == StartupAction.OpenLastScript) S.Startup = StartupAction.ShowNewProjectDialog;
        };
    }

    private void UpdateDetail()
    {
        Choice = (NewProjectChoice)Math.Max(0, _kinds.SelectedIndex);
        _desc.Text = Choice switch
        {
            NewProjectChoice.Empty => "Ein leeres Skript ohne Abschnitte.",
            NewProjectChoice.Simple => L("Ein Grundgerüst mit [Setup], [Languages], [Files], [Icons] und [Run]. Der Assistent fragt die Angaben Schritt für Schritt ab."),
            NewProjectChoice.Recent => _recent.Items.Count == 0 ? L("Noch keine Skripte geöffnet.") : L("Ein zuletzt bearbeitetes Skript wieder öffnen."),
            _ => "Ein vorhandenes Skript als Ausgangspunkt. Eigene Vorlagen-Ordner lassen sich in den Optionen angeben; die Beispiele von Inno Setup stehen immer zur Wahl.",
        };
        _wizard.Visibility = Choice == NewProjectChoice.Simple ? Visibility.Visible : Visibility.Collapsed;
        _templates.Visibility = Choice == NewProjectChoice.Template ? Visibility.Visible : Visibility.Collapsed;
        _recent.Visibility = Choice == NewProjectChoice.Recent ? Visibility.Visible : Visibility.Collapsed;
        if (Choice == NewProjectChoice.Recent && _recent.SelectedIndex < 0 && _recent.Items.Count > 0) _recent.SelectedIndex = 0;
        if (Choice == NewProjectChoice.Template && _templates.SelectedIndex < 0 && _templates.Items.Count > 0) _templates.SelectedIndex = 0;
    }

    private void Accept()
    {
        if (Choice == NewProjectChoice.Recent)
        {
            if (_recent.SelectedItem is not ListBoxItem { Tag: string r }) { Ui.Info(L("Bitte ein Skript auswählen.")); return; }
            TemplatePath = r;
        }
        if (Choice == NewProjectChoice.Template)
        {
            if (_templates.SelectedItem is not ListBoxItem { Tag: string p }) { Ui.Info(L("Bitte eine Vorlage auswählen.")); return; }
            TemplatePath = p;
        }
        DialogResult = true;
    }
}
