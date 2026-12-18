; Harbor Notes - demo installer script for Script Workbench screenshots.
; Harbor Notes is a made-up application.

#define AppName      "Harbor Notes"
#define AppVersion   "3.2.0"
#define AppPublisher "Harbor Software"
#define AppExe       "HarborNotes.exe"
#define AppId        "{{6E1B2D44-93A7-4C2F-8B0E-5D7A1F3C9E21}"

[Setup]
AppId={#AppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://example.com/harbornotes
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=docs\License.txt
InfoBeforeFile=docs\Readme.txt
OutputDir=Output
OutputBaseFilename=HarborNotes-{#AppVersion}-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#AppExe}
ChangesAssociations=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
en.SyncTitle=Cloud synchronization
en.SyncDesc=Where should Harbor Notes keep your notes?
de.SyncTitle=Cloud-Synchronisierung
de.SyncDesc=Wo soll Harbor Notes Ihre Notizen speichern?

[Types]
Name: "full";    Description: "Full installation"
Name: "compact"; Description: "Compact installation"
Name: "custom";  Description: "Custom installation"; Flags: iscustom

[Components]
Name: "main";    Description: "Harbor Notes";        Types: full compact custom; Flags: fixed
Name: "sync";    Description: "Sync engine";         Types: full
Name: "samples"; Description: "Sample notebooks";    Types: full

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "assocmd";     Description: "Open .md files with Harbor Notes"; Flags: unchecked

[Dirs]
Name: "{userdocs}\Harbor Notes"; Flags: uninsneveruninstall

[Files]
Source: "bin\{#AppExe}";      DestDir: "{app}"; Flags: ignoreversion; Components: main
Source: "bin\HarborSync.dll"; DestDir: "{app}"; Flags: ignoreversion; Components: sync
Source: "docs\Readme.txt";    DestDir: "{app}"; Flags: isreadme; Components: main
Source: "docs\License.txt";   DestDir: "{app}"; Components: main
Source: "samples\*";          DestDir: "{userdocs}\Harbor Notes\Samples"; Flags: onlyifdoesntexist recursesubdirs; Components: samples

[Icons]
Name: "{group}\{#AppName}";                       Filename: "{app}\{#AppExe}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}";                 Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Harbor Software\Harbor Notes"; ValueType: string; ValueName: "InstallDir"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Harbor Software\Harbor Notes"; ValueType: string; ValueName: "SyncMode"; ValueData: "{code:GetSyncMode}"
Root: HKA; Subkey: "Software\Classes\.md\OpenWithProgids"; ValueType: string; ValueName: "HarborNotes.md"; ValueData: ""; Flags: uninsdeletevalue; Tasks: assocmd
Root: HKA; Subkey: "Software\Classes\HarborNotes.md\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExe}"" ""%1"""; Flags: uninsdeletekey; Tasks: assocmd

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Harbor Notes\Cache"

[Code]
var
  SyncPage: TInputOptionWizardPage;

function IsUpgrade: Boolean;
var
  PrevDir: String;
begin
  Result := RegQueryStringValue(HKA, 'Software\Harbor Software\Harbor Notes',
    'InstallDir', PrevDir) and DirExists(PrevDir);
end;

procedure InitializeWizard;
begin
  SyncPage := CreateInputOptionPage(wpSelectTasks,
    CustomMessage('SyncTitle'), CustomMessage('SyncDesc'),
    'Choose a storage location, then click Next.', True, False);
  SyncPage.Add('Local folder only');
  SyncPage.Add('Harbor Cloud (requires account)');
  SyncPage.Add('Network share');
  SyncPage.SelectedValueIndex := 0;
  if IsUpgrade then
    Log('Existing installation found, keeping user data');
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  { The sync page only matters when the sync engine is installed }
  Result := (PageID = SyncPage.ID) and not WizardIsComponentSelected('sync');
end;

function GetSyncMode(Param: String): String;
begin
  case SyncPage.SelectedValueIndex of
    1: Result := 'cloud';
    2: Result := 'share';
  else
    Result := 'local';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    Log(Format('Installed %s with sync mode "%s"', ['{#AppVersion}', GetSyncMode('')]));
end;
