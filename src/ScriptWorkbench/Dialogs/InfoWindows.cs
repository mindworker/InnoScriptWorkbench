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
        Title = L("About Script Workbench");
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
        var ok = new Button { Content = L("Close"), IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right };
        bar.Child = ok;
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        var body = new StackPanel { Margin = new Thickness(22, 16, 22, 16) };
        body.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = L("Editor, form interface and debugger for Inno Setup scripts.\n\n") +
                   L("Compiling uses Inno Setup by Jordan Russell and Martijn Laan (jrsoftware.org), which must be installed separately.\n\n") +
                   "Verwendete Bibliotheken: AvalonEdit, AvalonDock (Dirkster), CommunityToolkit.Mvvm.",
        });
        var inst = AppState.Installation;
        body.Children.Add(new TextBlock
        {
            Margin = new Thickness(0, 12, 0, 0), Foreground = (Brush)FindResource("MutedTextBrush"), TextWrapping = TextWrapping.Wrap,
            Text = inst == null ? L("Inno Setup: not found") : $"Inno Setup {inst.Version}: {inst.Directory}",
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
        Title = L("Program Help – Script Workbench");
        Width = 720; Height = 640;
        var root = new DockPanel();
        var band = new Border { Style = (Style)FindResource("DialogBand") };
        var bs = new StackPanel();
        bs.Children.Add(new TextBlock { Text = L("How Script Workbench works"), Style = (Style)FindResource("DialogBandTitle") });
        bs.Children.Add(new TextBlock { Text = L("F1 opens the Inno Setup help for the word under the cursor."), Style = (Style)FindResource("DialogBandText") });
        band.Child = bs;
        DockPanel.SetDock(band, Dock.Top);
        root.Children.Add(band);
        var sp = new StackPanel { Margin = new Thickness(22, 14, 22, 22) };
        void H(string t) => sp.Children.Add(new TextBlock { Text = t, Style = (Style)FindResource("GroupTitle") });
        void P(string t) => sp.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        H(L("One text, many views"));
        P(L("The script is always the foundation. The views in the section tree (Setup Options, Files, Registry …) show the same text as a form or table. Every change made there lands in the script immediately and can be reverted with Undo (Ctrl+Z). Comments and formatting are preserved."));
        H(L("Compiling and debugging"));
        P(L("Ctrl+F9 compiles with ISCC. F9 compiles via the Inno Setup 7 compiler DLL and starts Setup in the debugger. Set breakpoints with F5 or by clicking the left margin; green dots mark lines where execution can pause. When paused, hovering the mouse pointer over {constants} and variables shows their value."));
        P(L("[PreCompile] and [PostCompile] are sections of this program: entries with Name, Parameters and Flags (abortonerror, cmdprompt, redirectoutput) run before or after compiling. Inno Setup itself ignores them."));
        H(L("Editor"));
        P(L("Ctrl+Space completes sections, directives, parameters, flags and constants. Ctrl+Shift+0…9 sets bookmarks, Ctrl+0…9 jumps to them. Ctrl+click on #include opens the file. Wavy lines mark unknown directives, parameters and flags."));
        H(L("Keyboard shortcuts"));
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
