using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace ScriptWorkbench.Infrastructure;

/// <summary>Symbole (Segoe Fluent Icons) und kleine UI-Helfer.</summary>
public static class Glyphs
{
    public const string New = "", Open = "", Save = "", SaveAs = "", SaveAll = "", Close = "",
        Undo = "", Redo = "", Cut = "", Copy = "", Paste = "", Delete = "", Find = "",
        Replace = "", Bookmark = "", GoTo = "", Comment = "", Options = "", Sections = "",
        Compile = "", Stop = "", OpenExternal = "", Run = "", RunToCursor = "", StepInto = "",
        StepOver = "", Pause = "", Terminate = "", Detach = "", Target = "", Params = "",
        Evaluate = "", Breakpoint = "", Guid = "", Wizard = "", Help = "", Folder = "",
        Add = "", Properties = "", Up = "", Down = "", Top = "", Bottom = "",
        Duplicate = "", SelectAll = "", Columns = "", Script = "", File = "", Language = "",
        Registry = "", Shortcut = "", Ini = "", Info = "", Warning = "", Error = "",
        Success = "", Debug = "", Code = "", Messages = "", Setup = "", Package = "",
        Sign = "", Font = "", Link = "", Database = "", Import = "", Export = "", Check = "";

    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static TextBlock Icon(string glyph, double size = 16, Brush? brush = null) => new()
    {
        Text = glyph, FontFamily = IconFont, FontSize = size, Width = size + 2, TextAlignment = TextAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, Foreground = brush ?? (Brush)Application.Current.FindResource("SlateBrush"),
    };
}

public static class Ui
{
    public static BitmapFrame? AppIcon { get; } = LoadIcon();

    private static BitmapFrame? LoadIcon()
    {
        try { return BitmapFrame.Create(new Uri("pack://application:,,,/Assets/app.ico")); } catch { return null; }
    }

    public static Window? Owner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;

    public static void Info(string text, string title = "Script Workbench") =>
        MessageBox.Show(Owner!, text, title, MessageBoxButton.OK, MessageBoxImage.Information);
    public static void Error(string text, string title = "Script Workbench") =>
        MessageBox.Show(Owner!, text, title, MessageBoxButton.OK, MessageBoxImage.Error);
    public static void Warn(string text, string title = "Script Workbench") =>
        MessageBox.Show(Owner!, text, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    public static bool Ask(string text, string title = "Script Workbench") =>
        MessageBox.Show(Owner!, text, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    public static MessageBoxResult AskCancel(string text, string title = "Script Workbench") =>
        MessageBox.Show(Owner!, text, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

    public const string ScriptFilter = "Inno Setup scripts (*.iss)|*.iss|ISPP include files (*.isi;*.ish)|*.isi;*.ish|All files (*.*)|*.*";

    /// <summary>Übersetzt die Beschreibungen eines Dateidialog-Filters („Beschreibung (*.x)|*.x|…“); der Teil in Klammern bleibt unverändert.</summary>
    public static string LocFilter(string filter)
    {
        var parts = filter.Split('|');
        for (int i = 0; i < parts.Length; i += 2)
        {
            var m = System.Text.RegularExpressions.Regex.Match(parts[i], @"^(.*?)(\s*\(.*\))$");
            parts[i] = m.Success ? L(m.Groups[1].Value) + m.Groups[2].Value : L(parts[i]);
        }
        return string.Join("|", parts);
    }

    public static string? PickFile(string filter = "All files (*.*)|*.*", string? initialDir = null, string? title = null)
    {
        var d = new OpenFileDialog { Filter = LocFilter(filter), Title = L(title ?? "Select File") };
        if (initialDir != null && Directory.Exists(initialDir)) d.InitialDirectory = initialDir;
        return d.ShowDialog(Owner) == true ? d.FileName : null;
    }

    public static string[] PickFiles(string filter = "All files (*.*)|*.*", string? initialDir = null)
    {
        var d = new OpenFileDialog { Filter = LocFilter(filter), Multiselect = true, Title = L("Select Files") };
        if (initialDir != null && Directory.Exists(initialDir)) d.InitialDirectory = initialDir;
        return d.ShowDialog(Owner) == true ? d.FileNames : [];
    }

    public static string? PickFolder(string? initialDir = null, string title = "Select Folder")
    {
        var d = new OpenFolderDialog { Title = L(title) };
        if (initialDir != null && Directory.Exists(initialDir)) d.InitialDirectory = initialDir;
        return d.ShowDialog(Owner) == true ? d.FolderName : null;
    }

    public static string? PickSaveFile(string filter, string? fileName = null, string? initialDir = null, string ext = ".iss")
    {
        var d = new SaveFileDialog { Filter = LocFilter(filter), FileName = fileName ?? "", DefaultExt = ext, AddExtension = true, Title = L("Save As") };
        if (initialDir != null && Directory.Exists(initialDir)) d.InitialDirectory = initialDir;
        return d.ShowDialog(Owner) == true ? d.FileName : null;
    }

    /// <summary>Setzt das Programmsymbol an jedes Fenster, das keins hat (auch Dialoge).</summary>
    public static void RegisterWindowIcons()
    {
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is Window w && w.Icon == null && AppIcon != null) w.Icon = AppIcon;
        }));
    }

    public static void ApplyDialogStyle(Window w)
    {
        w.Style = (Style)Application.Current.FindResource("DialogWindow");
        if (AppIcon != null) w.Icon = AppIcon;
        w.Owner ??= Owner is { } o && o != w && o.IsLoaded ? o : null;
        w.WindowStartupLocation = w.Owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
    }

    public static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Error(L("Could not be opened: ") + ex.Message); }
    }
}
