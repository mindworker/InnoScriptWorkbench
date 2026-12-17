namespace ScriptWorkbench.Views;

/// <summary>Spalten der Abschnittsansichten: Parametername → Überschrift.</summary>
public static class SectionColumns
{
    public static readonly (string Param, string Header)[] Common =
    [
        ("MinVersion", "Min. Version"), ("OnlyBelowVersion", "Max. Version"), ("Components", "Components"), ("Tasks", "Tasks"),
        ("Languages", "Languages"), ("Check", "Check"), ("BeforeInstall", "BeforeInstall"), ("AfterInstall", "AfterInstall"),
    ];

    private static readonly Dictionary<string, (string, string)[]> Own = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Types"] = [("Name", "Name"), ("Description", "Description"), ("Flags", "Flags")],
        ["Components"] = [("Name", "Name"), ("Description", "Description"), ("ExtraDiskSpaceRequired", "Required Space"), ("Types", "Types"), ("Flags", "Flags")],
        ["Tasks"] = [("Name", "Name"), ("Description", "Description"), ("GroupDescription", "Group Description"), ("Flags", "Flags"), ("Components", "Components")],
        ["Dirs"] = [("Name", "Name"), ("Flags", "Flags"), ("Attribs", "Attributes"), ("Permissions", "Permissions")],
        ["Files"] = [("Source", "Source"), ("DestName", "Destination Name"), ("#type", "File Type"), ("#srcdir", "Source Folder"), ("DestDir", "Destination Folder"),
            ("Flags", "Flags"), ("Attribs", "Attributes"), ("FontInstall", "FontInstall"), ("ExternalSize", "ExternalSize"),
            ("StrongAssemblyName", "StrongAssemblyName"), ("Permissions", "Permissions"), ("Excludes", "Excludes")],
        ["Icons"] = [("Name", "Name"), ("Filename", "File Name"), ("WorkingDir", "Working Directory"), ("AppUserModelID", "AppUserModelID"),
            ("Flags", "Flags"), ("IconFilename", "Icon File"), ("IconIndex", "Icon Index"), ("Parameters", "Parameters"), ("Comment", "Comment"), ("HotKey", "Hotkey")],
        ["INI"] = [("Filename", "File Name"), ("Section", "Section"), ("Key", "Key"), ("String", "Value"), ("Flags", "Flags")],
        ["InstallDelete"] = [("Type", "Type"), ("Name", "File Name")],
        ["UninstallDelete"] = [("Type", "Type"), ("Name", "File Name")],
        ["Registry"] = [("Root", "Root"), ("Subkey", "Subkey"), ("ValueType", "Value Type"), ("ValueName", "Value Name"), ("ValueData", "Value Data"), ("Flags", "Flags"), ("Permissions", "Permissions")],
        ["Run"] = [("Filename", "File Name"), ("Parameters", "Parameters"), ("WorkingDir", "Working Directory"), ("Flags", "Flags"), ("Description", "Description"), ("StatusMsg", "StatusMsg"), ("Verb", "Verb"), ("RunOnceId", "RunOnceId")],
        ["UninstallRun"] = [("Filename", "File Name"), ("Parameters", "Parameters"), ("WorkingDir", "Working Directory"), ("Flags", "Flags"), ("StatusMsg", "StatusMsg"), ("Verb", "Verb"), ("RunOnceId", "RunOnceId")],
        ["Languages"] = [("Name", "Name"), ("MessagesFile", "MessagesFile"), ("LicenseFile", "LicenseFile"), ("InfoBeforeFile", "InfoBeforeFile"), ("InfoAfterFile", "InfoAfterFile")],
        ["PreCompile"] = [("Name", "File Name"), ("Parameters", "Parameters"), ("Flags", "Flags")],
        ["PostCompile"] = [("Name", "File Name"), ("Parameters", "Parameters"), ("Flags", "Flags")],
        ["Messages"] = [("#id", "Message ID"), ("#lang", "Language"), ("#text", "Text")],
        ["CustomMessages"] = [("#id", "Message ID"), ("#lang", "Language"), ("#text", "Text")],
    };

    public static bool IsMessages(string section) =>
        section.Equals("Messages", StringComparison.OrdinalIgnoreCase) || section.Equals("CustomMessages", StringComparison.OrdinalIgnoreCase);

    public static List<(string Param, string Header)> For(string section)
    {
        var list = Own.TryGetValue(section, out var own) ? own.ToList() : [("Name", "Name")];
        if (IsMessages(section) || section is "PreCompile" or "PostCompile" || section.Equals("Languages", StringComparison.OrdinalIgnoreCase))
            return list;
        var schema = Core.Schema.InnoSchema.Instance.Section(section);
        foreach (var c in Common)
            if (!list.Any(l => l.Item1.Equals(c.Param, StringComparison.OrdinalIgnoreCase)) && (schema == null || schema.Param(c.Param) != null))
                list.Add(c);
        return list;
    }

    /// <summary>English titles of the sections for tree and menus.</summary>
    public static string Title(string section) => L(TitleEn(section));

    private static string TitleEn(string section) => section.ToLowerInvariant() switch
    {
        "setup" => "Setup Options",
        "types" => "Types",
        "components" => "Components",
        "tasks" => "Tasks",
        "dirs" => "Directories",
        "files" => "Files",
        "icons" => "Shortcuts",
        "ini" => "INI Entries",
        "installdelete" => "Delete on Install",
        "uninstalldelete" => "Delete on Uninstall",
        "languages" => "Languages",
        "messages" => "Messages",
        "custommessages" => "Custom Messages",
        "langoptions" => "Language Options",
        "registry" => "Registry",
        "run" => "Run After Installation",
        "uninstallrun" => "Run on Uninstall",
        "code" => "Code",
        "precompile" => "Before Compile",
        "postcompile" => "After Compile",
        _ => section,
    };

    public static readonly string[] TreeOrder =
        ["Setup", "Types", "Components", "Tasks", "Languages", "Messages", "CustomMessages", "LangOptions", "Files", "Dirs", "Icons",
         "INI", "InstallDelete", "UninstallDelete", "Registry", "Run", "UninstallRun", "Code", "PreCompile", "PostCompile"];
}
