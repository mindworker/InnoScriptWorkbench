; Setup for Script Workbench, built with Inno Setup 7 (see build-setup.ps1).
; Expects the output of "dotnet publish" in PublishDir.

#define AppName "Script Workbench"
#ifndef AppVersion
  #define AppVersion "0.9.1"
#endif
#ifndef PublishDir
  #define PublishDir "..\publish"
#endif

[Setup]
AppId={{0AAC704F-0F96-4846-AF06-2A12D13EC5B5}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Mindworker
AppPublisherURL=https://github.com/mindworker/InnoScriptWorkbench
AppSupportURL=https://github.com/mindworker/InnoScriptWorkbench/issues
AppUpdatesURL=https://github.com/mindworker/InnoScriptWorkbench/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\Script Workbench
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile=..\LICENSE
SetupIconFile=..\src\ScriptWorkbench\Assets\app.ico
UninstallDisplayIcon={app}\ScriptWorkbench.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
ChangesAssociations=yes
OutputDir=Output
OutputBaseFilename=ScriptWorkbench-{#AppVersion}-Setup
ShowLanguageDialog=auto

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
en.AssocIss=Open Inno Setup scripts (.iss) with Script Workbench
de.AssocIss=Inno-Setup-Skripte (.iss) mit Script Workbench öffnen
en.NeedDotNet=Script Workbench needs the .NET 10 Desktop Runtime (x64), which was not found on this computer.%n%nOpen the download page now? You can install the runtime before or after this setup.
de.NeedDotNet=Script Workbench benötigt die .NET 10 Desktop Runtime (x64), die auf diesem Computer nicht gefunden wurde.%n%nDownload-Seite jetzt öffnen? Die Runtime kann vor oder nach diesem Setup installiert werden.
en.NeedInno=Inno Setup 7 was not found. Script Workbench edits scripts without it, but needs it to compile and debug.%n%nOpen the Inno Setup download page now?
de.NeedInno=Inno Setup 7 wurde nicht gefunden. Script Workbench bearbeitet Skripte auch ohne, braucht es aber zum Kompilieren und Debuggen.%n%nDownload-Seite von Inno Setup jetzt öffnen?

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "assoc"; Description: "{cm:AssocIss}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\ScriptWorkbench.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\ScriptWorkbench.exe"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\.iss\OpenWithProgids"; ValueType: string; ValueName: "ScriptWorkbench.iss"; ValueData: ""; Flags: uninsdeletevalue; Tasks: assoc
Root: HKA; Subkey: "Software\Classes\ScriptWorkbench.iss"; ValueType: string; ValueName: ""; ValueData: "Inno Setup Script"; Flags: uninsdeletekey; Tasks: assoc
Root: HKA; Subkey: "Software\Classes\ScriptWorkbench.iss\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\ScriptWorkbench.exe,0"; Tasks: assoc
Root: HKA; Subkey: "Software\Classes\ScriptWorkbench.iss\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\ScriptWorkbench.exe"" ""%1"""; Tasks: assoc
Root: HKA; Subkey: "Software\Classes\Applications\ScriptWorkbench.exe\SupportedTypes"; ValueType: string; ValueName: ".iss"; ValueData: ""; Flags: uninsdeletekey

[Run]
Filename: "{app}\ScriptWorkbench.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
function HasDesktopRuntime10(): Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), FindRec) then
  try
    repeat
      if FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0 then
        Result := True;
    until Result or not FindNext(FindRec);
  finally
    FindClose(FindRec);
  end;
end;

function HasInnoSetup7(): Boolean;
begin
  Result := RegKeyExists(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 7_is1') or
            RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 7_is1');
end;

procedure OpenUrl(const Url: String);
var
  Code: Integer;
begin
  ShellExec('open', Url, '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and not WizardSilent then
  begin
    if not HasDesktopRuntime10() then
      if MsgBox(CustomMessage('NeedDotNet'), mbConfirmation, MB_YESNO) = IDYES then
        OpenUrl('https://dotnet.microsoft.com/download/dotnet/10.0');
    if not HasInnoSetup7() then
      if MsgBox(CustomMessage('NeedInno'), mbConfirmation, MB_YESNO) = IDYES then
        OpenUrl('https://jrsoftware.org/isdl.php');
  end;
end;
