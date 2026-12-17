namespace ScriptWorkbench.Views;

/// <summary>Spalten der Abschnittsansichten: Parametername → Überschrift.</summary>
public static class SectionColumns
{
    public static readonly (string Param, string Header)[] Common =
    [
        ("MinVersion", "Min.-Version"), ("OnlyBelowVersion", "Max.-Version"), ("Components", "Komponenten"), ("Tasks", "Tasks"),
        ("Languages", "Sprachen"), ("Check", "Check"), ("BeforeInstall", "BeforeInstall"), ("AfterInstall", "AfterInstall"),
    ];

    private static readonly Dictionary<string, (string, string)[]> Own = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Types"] = [("Name", "Name"), ("Description", "Beschreibung"), ("Flags", "Flags")],
        ["Components"] = [("Name", "Name"), ("Description", "Beschreibung"), ("ExtraDiskSpaceRequired", "Platzbedarf"), ("Types", "Typen"), ("Flags", "Flags")],
        ["Tasks"] = [("Name", "Name"), ("Description", "Beschreibung"), ("GroupDescription", "Gruppenbeschreibung"), ("Flags", "Flags"), ("Components", "Komponenten")],
        ["Dirs"] = [("Name", "Name"), ("Flags", "Flags"), ("Attribs", "Attribute"), ("Permissions", "Rechte")],
        ["Files"] = [("Source", "Quelle"), ("DestName", "Zielname"), ("#type", "Dateityp"), ("#srcdir", "Quellordner"), ("DestDir", "Zielordner"),
            ("Flags", "Flags"), ("Attribs", "Attribute"), ("FontInstall", "FontInstall"), ("ExternalSize", "ExternalSize"),
            ("StrongAssemblyName", "StrongAssemblyName"), ("Permissions", "Rechte"), ("Excludes", "Excludes")],
        ["Icons"] = [("Name", "Name"), ("Filename", "Dateiname"), ("WorkingDir", "Arbeitsverzeichnis"), ("AppUserModelID", "AppUserModelID"),
            ("Flags", "Flags"), ("IconFilename", "Symboldatei"), ("IconIndex", "Symbolindex"), ("Parameters", "Parameter"), ("Comment", "Kommentar"), ("HotKey", "Hotkey")],
        ["INI"] = [("Filename", "Dateiname"), ("Section", "Sektion"), ("Key", "Schlüssel"), ("String", "Wert"), ("Flags", "Flags")],
        ["InstallDelete"] = [("Type", "Typ"), ("Name", "Dateiname")],
        ["UninstallDelete"] = [("Type", "Typ"), ("Name", "Dateiname")],
        ["Registry"] = [("Root", "Root"), ("Subkey", "Unterschlüssel"), ("ValueType", "Werttyp"), ("ValueName", "Wertname"), ("ValueData", "Wertdaten"), ("Flags", "Flags"), ("Permissions", "Rechte")],
        ["Run"] = [("Filename", "Dateiname"), ("Parameters", "Parameter"), ("WorkingDir", "Arbeitsverzeichnis"), ("Flags", "Flags"), ("Description", "Beschreibung"), ("StatusMsg", "StatusMsg"), ("Verb", "Verb"), ("RunOnceId", "RunOnceId")],
        ["UninstallRun"] = [("Filename", "Dateiname"), ("Parameters", "Parameter"), ("WorkingDir", "Arbeitsverzeichnis"), ("Flags", "Flags"), ("StatusMsg", "StatusMsg"), ("Verb", "Verb"), ("RunOnceId", "RunOnceId")],
        ["Languages"] = [("Name", "Name"), ("MessagesFile", "MessagesFile"), ("LicenseFile", "LicenseFile"), ("InfoBeforeFile", "InfoBeforeFile"), ("InfoAfterFile", "InfoAfterFile")],
        ["PreCompile"] = [("Name", "Dateiname"), ("Parameters", "Parameter"), ("Flags", "Flags")],
        ["PostCompile"] = [("Name", "Dateiname"), ("Parameters", "Parameter"), ("Flags", "Flags")],
        ["Messages"] = [("#id", "Meldungs-ID"), ("#lang", "Sprache"), ("#text", "Text")],
        ["CustomMessages"] = [("#id", "Meldungs-ID"), ("#lang", "Sprache"), ("#text", "Text")],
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

    /// <summary>Deutsche Bezeichnungen der Abschnitte für Baum und Menüs.</summary>
    public static string Title(string section) => L(TitleDe(section));

    private static string TitleDe(string section) => section.ToLowerInvariant() switch
    {
        "setup" => "Setup-Optionen",
        "types" => "Typen",
        "components" => "Komponenten",
        "tasks" => "Tasks",
        "dirs" => "Verzeichnisse",
        "files" => "Dateien",
        "icons" => "Verknüpfungen",
        "ini" => "INI-Einträge",
        "installdelete" => "Beim Installieren löschen",
        "uninstalldelete" => "Beim Deinstallieren löschen",
        "languages" => "Sprachen",
        "messages" => "Meldungen",
        "custommessages" => "Eigene Meldungen",
        "langoptions" => "Sprachoptionen",
        "registry" => "Registry",
        "run" => "Ausführen nach Installation",
        "uninstallrun" => "Ausführen bei Deinstallation",
        "code" => "Code",
        "precompile" => "Vor dem Kompilieren",
        "postcompile" => "Nach dem Kompilieren",
        _ => section,
    };

    public static readonly string[] TreeOrder =
        ["Setup", "Types", "Components", "Tasks", "Languages", "Messages", "CustomMessages", "LangOptions", "Files", "Dirs", "Icons",
         "INI", "InstallDelete", "UninstallDelete", "Registry", "Run", "UninstallRun", "Code", "PreCompile", "PostCompile"];
}
