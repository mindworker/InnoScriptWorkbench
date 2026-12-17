namespace ScriptWorkbench.Core.Generators;

/// <summary>Ein Block von Zeilen, die in einen Abschnitt eingefügt werden sollen.</summary>
public sealed record SectionLines(string Section, IReadOnlyList<string> Lines);

/// <summary>Erzeugt die Einträge der Hilfsdialoge im Projekt-Menü.</summary>
public static class HelperGenerators
{
    public static string Q(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";

    public static List<SectionLines> FileAssociation(string extension, string typeName, string description,
        string program, string iconFile, int iconIndex)
    {
        var ext = extension.StartsWith('.') ? extension : "." + extension;
        var lines = new List<string>
        {
            $"Root: HKA; Subkey: \"Software\\Classes\\{ext}\\OpenWithProgids\"; ValueType: string; ValueName: {Q(typeName)}; ValueData: \"\"; Flags: uninsdeletevalue",
            $"Root: HKA; Subkey: \"Software\\Classes\\{typeName}\"; ValueType: string; ValueName: \"\"; ValueData: {Q(description)}; Flags: uninsdeletekey",
            $"Root: HKA; Subkey: \"Software\\Classes\\{typeName}\\DefaultIcon\"; ValueType: string; ValueName: \"\"; ValueData: {Q((iconFile.Length > 0 ? iconFile : program) + "," + iconIndex)}",
            $"Root: HKA; Subkey: \"Software\\Classes\\{typeName}\\shell\\open\\command\"; ValueType: string; ValueName: \"\"; ValueData: {Q("\"" + program + "\" \"%1\"")}",
            $"Root: HKA; Subkey: \"Software\\Classes\\Applications\\{Path.GetFileName(program)}\\SupportedTypes\"; ValueType: string; ValueName: {Q(ext)}; ValueData: \"\"",
        };
        return [new("Registry", lines), new("Setup", ["ChangesAssociations=yes"])];
    }

    public static List<SectionLines> InstallFonts(IEnumerable<(string FontName, string FileName)> fonts) =>
    [
        new("Files", fonts.Select(f =>
            $"Source: {Q(f.FileName)}; DestDir: \"{{autofonts}}\"; FontInstall: {Q(f.FontName)}; Flags: onlyifdoesntexist uninsneveruninstall").ToList())
    ];

    public static List<SectionLines> InternetShortcut(string fileName, string url)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var file = fileName.EndsWith(".url", StringComparison.OrdinalIgnoreCase) ? fileName : fileName + ".url";
        return
        [
            new("INI", [$"Filename: \"{{app}}\\{file}\"; Section: \"InternetShortcut\"; Key: \"URL\"; String: {Q(url)}"]),
            new("Icons", [$"Name: \"{{group}}\\{name}\"; Filename: \"{{app}}\\{file}\""]),
            new("UninstallDelete", [$"Type: files; Name: \"{{app}}\\{file}\""]),
        ];
    }

    public static List<SectionLines> UninstallIcon(string appNameReference = "{#SetupSetting(\"AppName\")}") =>
        [new("Icons", [$"Name: \"{{group}}\\{{cm:UninstallProgram,{appNameReference}}}\"; Filename: \"{{uninstallexe}}\""])];

    /// <summary>ODBC-Datenquelle: Einträge unter ODBC.INI.</summary>
    public static List<SectionLines> OdbcProfile(string name, string driver, IEnumerable<(string Name, string Type, string Data)> values)
    {
        var lines = new List<string>
        {
            $"Root: HKA; Subkey: \"Software\\ODBC\\ODBC.INI\\ODBC Data Sources\"; ValueType: string; ValueName: {Q(name)}; ValueData: {Q(driver)}; Flags: uninsdeletevalue",
            $"Root: HKA; Subkey: \"Software\\ODBC\\ODBC.INI\\{name}\"; Flags: uninsdeletekey",
        };
        foreach (var v in values)
            lines.Add($"Root: HKA; Subkey: \"Software\\ODBC\\ODBC.INI\\{name}\"; ValueType: {v.Type}; ValueName: {Q(v.Name)}; ValueData: {Q(v.Data)}");
        return [new("Registry", lines)];
    }

    /// <summary>BDE-Alias (Borland Database Engine) über die Konfigurationsdatei IDAPI32.CFG ist nicht skriptbar;
    /// wie üblich wird ein Eintrag für das Hilfsprogramm in [Run] erzeugt.</summary>
    public static List<SectionLines> BdeAlias(string alias, string path, string driver, bool deleteFirst)
    {
        var lines = new List<string>();
        if (deleteFirst)
            lines.Add($"Filename: \"{{app}}\\bdealias.exe\"; Parameters: {Q($"/delete \"{alias}\"")}; Flags: runhidden waituntilterminated");
        lines.Add($"Filename: \"{{app}}\\bdealias.exe\"; Parameters: {Q($"/create \"{alias}\" \"{driver}\" \"{path}\"")}; Flags: runhidden waituntilterminated");
        return [new("Run", lines)];
    }

    public static string NewGuidAppId() => "{{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
}
