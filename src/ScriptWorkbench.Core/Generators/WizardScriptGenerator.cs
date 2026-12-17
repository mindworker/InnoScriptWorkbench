using ScriptWorkbench.Core.Localization;
using System.Text;

namespace ScriptWorkbench.Core.Generators;

public sealed class WizardFileItem
{
    public string Source { get; set; } = "";
    public string DestDir { get; set; } = "{app}";
    public bool Recursive { get; set; }
    public bool IsFolder { get; set; }
}

public sealed class WizardLanguage
{
    public string Name { get; set; } = "";
    public string MessagesFile { get; set; } = "";
}

/// <summary>Eingaben des Skript-Assistenten.</summary>
public sealed class WizardData
{
    public bool EmptyScript { get; set; }
    // Applikation
    public string AppName { get; set; } = "Meine Anwendung";
    public string AppVersion { get; set; } = "1.0";
    public string AppPublisher { get; set; } = "";
    public string AppUrl { get; set; } = "";
    // Ordner
    public string DestBase { get; set; } = "{autopf}";
    public string DestBaseCustom { get; set; } = "";
    public string AppDirName { get; set; } = "Meine Anwendung";
    public bool AllowDirChange { get; set; } = true;
    public bool NoAppDir { get; set; }
    // Dateien
    public string MainExe { get; set; } = "";
    public bool NoMainExe { get; set; }
    public bool RunAfterInstall { get; set; } = true;
    public List<WizardFileItem> OtherFiles { get; set; } = new();
    // Verknüpfungen
    public string GroupName { get; set; } = "Meine Anwendung";
    public bool AllowGroupChange { get; set; } = true;
    public bool AllowNoIcons { get; set; }
    public bool InternetShortcut { get; set; }
    public bool UninstallIcon { get; set; }
    public bool DesktopIcon { get; set; } = true;
    // Dokumentation
    public string LicenseFile { get; set; } = "";
    public string InfoBeforeFile { get; set; } = "";
    public string InfoAfterFile { get; set; } = "";
    // Installationsmodus
    public string PrivilegesRequired { get; set; } = "admin";
    public bool AllowPrivilegesOverride { get; set; }
    // Sprachen
    public List<WizardLanguage> Languages { get; set; } = new() { new() { Name = "english", MessagesFile = "compiler:Default.isl" } };
    // Compiler
    public string OutputDir { get; set; } = "";
    public string OutputBaseFilename { get; set; } = "mysetup";
    public string SetupIconFile { get; set; } = "";
    public string Password { get; set; } = "";
    public bool Encryption { get; set; }
    // ISPP
    public bool UseDefines { get; set; } = true;
}

/// <summary>Erzeugt ein Skript aus den Eingaben des Assistenten.</summary>
public static class WizardScriptGenerator
{
    public static string Generate(WizardData d, string eol = "\r\n")
    {
        var sb = new StringBuilder();
        void L(string s = "") => sb.Append(s).Append(eol);
        if (d.EmptyScript) { L("[Setup]"); return sb.ToString(); }

        string exeName = d.NoMainExe || string.IsNullOrWhiteSpace(d.MainExe) ? "" : Path.GetFileName(d.MainExe);
        string Name() => d.UseDefines ? "{#MyAppName}" : d.AppName;
        string Ver() => d.UseDefines ? "{#MyAppVersion}" : d.AppVersion;
        string Pub() => d.UseDefines ? "{#MyAppPublisher}" : d.AppPublisher;
        string Url() => d.UseDefines ? "{#MyAppURL}" : d.AppUrl;
        string Exe() => d.UseDefines ? "{#MyAppExeName}" : exeName;

        L(Loc.L("; Skript erstellt mit dem Skript-Assistenten von Script Workbench."));
        L(Loc.L("; Die Dokumentation zu Inno Setup erläutert alle Abschnitte und Direktiven."));
        L();
        if (d.UseDefines)
        {
            L($"#define MyAppName \"{d.AppName}\"");
            L($"#define MyAppVersion \"{d.AppVersion}\"");
            if (d.AppPublisher.Length > 0) L($"#define MyAppPublisher \"{d.AppPublisher}\"");
            if (d.AppUrl.Length > 0) L($"#define MyAppURL \"{d.AppUrl}\"");
            if (exeName.Length > 0) L($"#define MyAppExeName \"{exeName}\"");
            L();
        }
        L("[Setup]");
        L(Loc.L("; Hinweis: AppId kennzeichnet diese Anwendung eindeutig. Für andere Anwendungen nicht wiederverwenden."));
        L("AppId={{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}");
        L($"AppName={Name()}");
        L($"AppVersion={Ver()}");
        L($"AppVerName={Name()} {Ver()}");
        if (d.AppPublisher.Length > 0) L($"AppPublisher={Pub()}");
        if (d.AppUrl.Length > 0)
        {
            L($"AppPublisherURL={Url()}");
            L($"AppSupportURL={Url()}");
            L($"AppUpdatesURL={Url()}");
        }
        if (d.NoAppDir)
        {
            L("CreateAppDir=no");
        }
        else
        {
            var baseDir = d.DestBase == "custom" ? d.DestBaseCustom : d.DestBase;
            L($"DefaultDirName={baseDir}\\{(d.UseDefines && d.AppDirName == d.AppName ? "{#MyAppName}" : d.AppDirName)}");
            if (!d.AllowDirChange) L("DisableDirPage=yes");
        }
        if (exeName.Length > 0 && !d.NoAppDir) L($"UninstallDisplayIcon={{app}}\\{Exe()}");
        L(Loc.L("; \"ArchitecturesAllowed=x64compatible\" beschränkt Setup auf Systeme, die x64-Programme ausführen können."));
        L("ArchitecturesAllowed=x64compatible");
        L("ArchitecturesInstallIn64BitMode=x64compatible");
        if (!d.NoAppDir || exeName.Length > 0)
        {
            L($"DefaultGroupName={(d.UseDefines && d.GroupName == d.AppName ? "{#MyAppName}" : d.GroupName)}");
            if (!d.AllowGroupChange) L("DisableProgramGroupPage=yes");
            if (d.AllowNoIcons) L("AllowNoIcons=yes");
        }
        if (d.LicenseFile.Length > 0) L($"LicenseFile={d.LicenseFile}");
        if (d.InfoBeforeFile.Length > 0) L($"InfoBeforeFile={d.InfoBeforeFile}");
        if (d.InfoAfterFile.Length > 0) L($"InfoAfterFile={d.InfoAfterFile}");
        if (d.PrivilegesRequired == "lowest") L("PrivilegesRequired=lowest");
        if (d.AllowPrivilegesOverride) L("PrivilegesRequiredOverridesAllowed=dialog");
        if (d.OutputDir.Length > 0) L($"OutputDir={d.OutputDir}");
        if (d.OutputBaseFilename.Length > 0) L($"OutputBaseFilename={d.OutputBaseFilename}");
        if (d.SetupIconFile.Length > 0) L($"SetupIconFile={d.SetupIconFile}");
        if (d.Password.Length > 0)
        {
            L($"Password={d.Password}");
            if (d.Encryption) L("Encryption=yes");
        }
        L("SolidCompression=yes");
        L("WizardStyle=modern");

        if (d.Languages.Count > 0)
        {
            L();
            L("[Languages]");
            foreach (var lang in d.Languages)
                L($"Name: \"{lang.Name}\"; MessagesFile: \"{lang.MessagesFile}\"");
        }

        bool anyIcon = exeName.Length > 0;
        if (anyIcon && d.DesktopIcon)
        {
            L();
            L("[Tasks]");
            L("Name: \"desktopicon\"; Description: \"{cm:CreateDesktopIcon}\"; GroupDescription: \"{cm:AdditionalIcons}\"; Flags: unchecked");
        }

        if (exeName.Length > 0 || d.OtherFiles.Count > 0)
        {
            L();
            L("[Files]");
            if (exeName.Length > 0)
                L($"Source: \"{d.MainExe}\"; DestDir: \"{{app}}\"; Flags: ignoreversion");
            foreach (var f in d.OtherFiles)
            {
                if (f.IsFolder)
                    L($"Source: \"{f.Source.TrimEnd('\\')}\\*\"; DestDir: \"{f.DestDir}\"; Flags: ignoreversion{(f.Recursive ? " recursesubdirs createallsubdirs" : "")}");
                else
                    L($"Source: \"{f.Source}\"; DestDir: \"{f.DestDir}\"; Flags: ignoreversion");
            }
            L(Loc.L("; Hinweis: \"Flags: ignoreversion\" nicht für gemeinsam genutzte Systemdateien verwenden."));
        }

        if (exeName.Length > 0 || d.InternetShortcut || d.UninstallIcon)
        {
            L();
            L("[Icons]");
            if (exeName.Length > 0) L($"Name: \"{{group}}\\{Name()}\"; Filename: \"{{app}}\\{Exe()}\"");
            if (d.InternetShortcut && d.AppUrl.Length > 0)
                L($"Name: \"{{group}}\\{{cm:ProgramOnTheWeb,{Name()}}}\"; Filename: \"{Url()}\"");
            if (d.UninstallIcon) L($"Name: \"{{group}}\\{{cm:UninstallProgram,{Name()}}}\"; Filename: \"{{uninstallexe}}\"");
            if (exeName.Length > 0 && d.DesktopIcon)
                L($"Name: \"{{autodesktop}}\\{Name()}\"; Filename: \"{{app}}\\{Exe()}\"; Tasks: desktopicon");
        }

        if (exeName.Length > 0 && d.RunAfterInstall)
        {
            L();
            L("[Run]");
            L($"Filename: \"{{app}}\\{Exe()}\"; Description: \"{{cm:LaunchProgram,{EscapeBraces(Name())}}}\"; Flags: nowait postinstall skipifsilent");
        }
        return sb.ToString();
    }

    private static string EscapeBraces(string s) => s.StartsWith("{#") ? s : s.Replace("{", "{{");
}
