using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScriptWorkbench.Infrastructure;

namespace ScriptWorkbench.Dialogs;

/// <summary>Über-Dialog.</summary>
public sealed class AboutWindow : Window
{
    public AboutWindow()
    {
        Ui.ApplyDialogStyle(this);
        Title = L("Über Script Workbench");
        Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        var root = new DockPanel();
        var band = new Border { Style = (Style)FindResource("DialogBand"), Padding = new Thickness(22, 20, 22, 20) };
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/app256.png")), Width = 64, Height = 64, Margin = new Thickness(0, 0, 16, 0) });
        var hs = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        hs.Children.Add(new TextBlock { Text = L("Script Workbench"), Style = (Style)FindResource("DialogBandTitle"), FontSize = 20 });
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        hs.Children.Add(new TextBlock { Text = LF("Version {0}", ver?.ToString(3)), Style = (Style)FindResource("DialogBandText") });
        head.Children.Add(hs);
        band.Child = head;
        DockPanel.SetDock(band, Dock.Top);
        root.Children.Add(band);
        var bar = new Border { Style = (Style)FindResource("ButtonBar") };
        var ok = new Button { Content = L("Schließen"), IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right };
        bar.Child = ok;
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        var body = new StackPanel { Margin = new Thickness(22, 16, 22, 16) };
        body.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = L("Editor, Formular-Oberfläche und Debugger für Inno-Setup-Skripte.\n\n") +
                   L("Kompiliert wird mit Inno Setup von Jordan Russell und Martijn Laan (jrsoftware.org), das separat installiert sein muss.\n\n") +
                   "Verwendete Bibliotheken: AvalonEdit, AvalonDock (Dirkster), CommunityToolkit.Mvvm.",
        });
        var inst = AppState.Installation;
        body.Children.Add(new TextBlock
        {
            Margin = new Thickness(0, 12, 0, 0), Foreground = (Brush)FindResource("MutedTextBrush"), TextWrapping = TextWrapping.Wrap,
            Text = inst == null ? L("Inno Setup: nicht gefunden") : $"Inno Setup {inst.Version}: {inst.Directory}",
        });
        root.Children.Add(body);
        Content = root;
    }
}

/// <summary>Programmhilfe: Überblick und alle Tastenkürzel.</summary>
public sealed class ProgramHelpWindow : Window
{
    public ProgramHelpWindow(IEnumerable<AppCommand> commands)
    {
        Ui.ApplyDialogStyle(this);
        ShowInTaskbar = true;
        Title = L("Programmhilfe – Script Workbench");
        Width = 720; Height = 640;
        var root = new DockPanel();
        var band = new Border { Style = (Style)FindResource("DialogBand") };
        var bs = new StackPanel();
        bs.Children.Add(new TextBlock { Text = L("So arbeitet Script Workbench"), Style = (Style)FindResource("DialogBandTitle") });
        bs.Children.Add(new TextBlock { Text = L("F1 öffnet die Inno-Setup-Hilfe zum Wort unter dem Cursor."), Style = (Style)FindResource("DialogBandText") });
        band.Child = bs;
        DockPanel.SetDock(band, Dock.Top);
        root.Children.Add(band);
        var sp = new StackPanel { Margin = new Thickness(22, 14, 22, 22) };
        void H(string t) => sp.Children.Add(new TextBlock { Text = t, Style = (Style)FindResource("GroupTitle") });
        void P(string t) => sp.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        H(L("Ein Text, viele Ansichten"));
        P(L("Das Skript ist immer die Grundlage. Die Ansichten im Sektionenbaum (Setup-Optionen, Dateien, Registry …) zeigen denselben Text als Formular oder Tabelle. Jede Änderung dort landet sofort im Skript und lässt sich mit Rückgängig (Strg+Z) zurücknehmen. Kommentare und Formatierung bleiben erhalten."));
        H(L("Kompilieren und Debuggen"));
        P(L("Strg+F9 kompiliert mit ISCC. F9 kompiliert über die Compiler-DLL von Inno Setup 7 und startet Setup im Debugger. Haltepunkte setzt F5 oder ein Klick auf den linken Rand; grüne Punkte markieren Zeilen, auf denen angehalten werden kann. Beim Anhalten zeigt der Mauszeiger über {Konstanten} und Variablen deren Wert."));
        P(L("[PreCompile] und [PostCompile] sind Abschnitte dieses Programms: Einträge mit Name, Parameters und Flags (abortonerror, cmdprompt, redirectoutput) laufen vor bzw. nach dem Kompilieren. Inno Setup selbst ignoriert sie."));
        H(L("Editor"));
        P(L("Strg+Leertaste vervollständigt Abschnitte, Direktiven, Parameter, Flags und Konstanten. Strg+Umschalt+0…9 setzt Lesezeichen, Strg+0…9 springt dorthin. Strg+Klick auf #include öffnet die Datei. Wellenlinien zeigen unbekannte Direktiven, Parameter und Flags."));
        H(L("Tastenkürzel"));
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var c in commands.Where(c => !string.IsNullOrEmpty(c.Gesture)).OrderBy(c => c.PlainText))
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int r = grid.RowDefinitions.Count - 1;
            var a = new TextBlock { Text = c.PlainText.TrimEnd('.', ' ', '…'), Margin = new Thickness(0, 1, 0, 1) };
            var b = new TextBlock { Text = c.GestureText, Foreground = (Brush)FindResource("SlateBrush"), FontWeight = FontWeights.SemiBold };
            Grid.SetRow(a, r); Grid.SetRow(b, r); Grid.SetColumn(b, 1);
            grid.Children.Add(a); grid.Children.Add(b);
        }
        sp.Children.Add(grid);
        root.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }
}
