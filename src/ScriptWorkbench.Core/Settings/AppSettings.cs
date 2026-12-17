using System.Text.Json;
using System.Text.Json.Serialization;
using ScriptWorkbench.Core.Compiler;
using ScriptWorkbench.Core.IO;

namespace ScriptWorkbench.Core.Settings;

public enum StartupAction { ShowNewProjectDialog, OpenLastScript, BlankScript }
public enum BoolStyle { YesNo, TrueFalse, OneZero }
public enum TabCloseMode { ActiveTab, TabBar, Both }

public sealed class StyleSetting
{
    public string Foreground { get; set; } = "#000000";
    public string? Background { get; set; }
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public bool Underline { get; set; }
}

public sealed class AppSettings
{
    // Allgemein
    /// <summary>Sprache der Oberfläche (Code wie „de“, „en“); leer = Systemsprache.</summary>
    public string UiLanguage { get; set; } = "";
    public StartupAction Startup { get; set; } = StartupAction.ShowNewProjectDialog;
    public string StartupSection { get; set; } = "Script";
    public BoolStyle BoolStyle { get; set; } = BoolStyle.YesNo;
    public bool FullPathInTitle { get; set; } = true;
    public bool AutoSaveBeforeCompile { get; set; }
    public bool BackupOnSave { get; set; }
    public bool UndoAfterSave { get; set; } = true;
    public bool PauseOnExceptions { get; set; } = true;
    public bool VerifyCompiledScript { get; set; }
    public SaveEncoding SaveEncoding { get; set; } = SaveEncoding.Auto;
    public bool UseRelativePaths { get; set; } = true;
    public bool LowPriorityCompile { get; set; } = true;
    public bool RunAsAdminWhenDebugging { get; set; }

    // Anzeige
    public TabCloseMode TabClose { get; set; } = TabCloseMode.Both;
    public bool TabIcons { get; set; } = true;
    public bool GridLines { get; set; } = true;
    public bool ShowCommentsInSections { get; set; }
    public bool ShowCommentsAsValues { get; set; }
    public int ToolbarIconSize { get; set; } = 16;
    public string ToolbarTextMode { get; set; } = "IconsSelectiveText";
    public bool LockToolbars { get; set; }
    public string Theme { get; set; } = "System";

    // Editor
    public int TabWidth { get; set; } = 2;
    public bool AutoComplete { get; set; } = true;
    public bool SyntaxHighlighting { get; set; } = true;
    public bool UnderlineErrors { get; set; } = true;
    public bool AutoIndent { get; set; } = true;
    public bool CursorBeyondEol { get; set; }
    public bool WordWrap { get; set; }
    public bool TabsToSpaces { get; set; } = true;
    public int RightMargin { get; set; } = 120;
    public bool ShowRightMargin { get; set; }
    public bool HighlightCurrentLine { get; set; } = true;
    public bool IndentationGuides { get; set; } = true;
    public bool ShowLineNumbers { get; set; } = true;
    public bool ShowEditorStatus { get; set; } = true;
    public string FontFamily { get; set; } = "Consolas";
    public double FontSize { get; set; } = 13;
    public string EditorBackground { get; set; } = "#FFFFFF";
    public string CurrentLineColor { get; set; } = "#F3F7FF";
    public string EditorForeground { get; set; } = "#000000";
    public string CaretColor { get; set; } = "#000000";

    public Dictionary<string, StyleSetting> InnoStyles { get; set; } = DefaultInnoStyles();
    public Dictionary<string, StyleSetting> PascalStyles { get; set; } = DefaultPascalStyles();

    // Compiler
    public string? CompilerDirectory { get; set; }
    public List<SignToolDef> SignTools { get; set; } = new();

    // Zustand
    public List<string> RecentFiles { get; set; } = new();
    public List<string> OpenFiles { get; set; } = new();
    public Dictionary<string, List<ColumnSetting>> Columns { get; set; } = new();
    public bool ShowNewProjectDialog { get; set; } = true;
    public string DebugParameters { get; set; } = "";
    public string? DockLayout { get; set; }
    public double WindowLeft { get; set; } = double.NaN;
    public double WindowTop { get; set; } = double.NaN;
    public double WindowWidth { get; set; } = 1200;
    public double WindowHeight { get; set; } = 800;
    public bool WindowMaximized { get; set; }
    public Dictionary<string, string> Shortcuts { get; set; } = new();
    public List<string> TemplateFolders { get; set; } = new();

    public static Dictionary<string, StyleSetting> DefaultInnoStyles() => new()
    {
        ["Default"] = new() { Foreground = "#000000" },
        ["Section"] = new() { Foreground = "#000080", Bold = true },
        ["Directive"] = new() { Foreground = "#0000C0" },
        ["Parameter"] = new() { Foreground = "#0000C0" },
        ["String"] = new() { Foreground = "#A31515" },
        ["Constant"] = new() { Foreground = "#008080" },
        ["Flag"] = new() { Foreground = "#7F007F" },
        ["Comment"] = new() { Foreground = "#008000", Italic = true },
        ["Preprocessor"] = new() { Foreground = "#808000" },
        ["Number"] = new() { Foreground = "#098658" },
        ["Error"] = new() { Foreground = "#FF0000", Underline = true },
    };

    public static Dictionary<string, StyleSetting> DefaultPascalStyles() => new()
    {
        ["Default"] = new() { Foreground = "#000000" },
        ["Keyword"] = new() { Foreground = "#0000FF", Bold = true },
        ["String"] = new() { Foreground = "#A31515" },
        ["Number"] = new() { Foreground = "#098658" },
        ["Comment"] = new() { Foreground = "#008000", Italic = true },
        ["Symbol"] = new() { Foreground = "#000000" },
        ["Directive"] = new() { Foreground = "#808000" },
    };

    // --- Laden/Speichern
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals, Converters = { new JsonStringEnumConverter() } };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScriptWorkbench", "settings.json");

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json);
                if (s != null)
                {
                    foreach (var (k, v) in DefaultInnoStyles()) s.InnoStyles.TryAdd(k, v);
                    foreach (var (k, v) in DefaultPascalStyles()) s.PascalStyles.TryAdd(k, v);
                    return s;
                }
            }
        }
        catch { /* beschädigte Datei → Vorgaben */ }
        return new AppSettings();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }

    public string Export() => JsonSerializer.Serialize(this, Json);
    public static AppSettings Import(string json) => JsonSerializer.Deserialize<AppSettings>(json, Json) ?? new AppSettings();

    public void AddRecent(string file)
    {
        RecentFiles.RemoveAll(f => f.Equals(file, StringComparison.OrdinalIgnoreCase));
        RecentFiles.Insert(0, file);
        if (RecentFiles.Count > 12) RecentFiles.RemoveRange(12, RecentFiles.Count - 12);
        try { Save(); } catch { /* Liste bleibt im Speicher; beim Beenden folgt der nächste Versuch */ }
    }

    public string FormatBool(bool value) => BoolStyle switch
    {
        BoolStyle.TrueFalse => value ? "true" : "false",
        BoolStyle.OneZero => value ? "1" : "0",
        _ => value ? "yes" : "no",
    };
}

public sealed class ColumnSetting
{
    public string Name { get; set; } = "";
    public bool Visible { get; set; } = true;
    public double Width { get; set; } = 120;
}
