; Setup file for Windows, built by build.ps1. Installs for the current user only, so it needs no administrator rights.
; Settings and history (%LOCALAPPDATA%\EyeRest) are never touched.
; build.ps1 passes AppVersion and Source.

[Setup]
; Never change AppId: an update would install beside the old version instead of replacing it.
AppId={{6F1C2A8E-3B4D-4E59-9A57-2D8C0B7E41F3}
AppName=Recenter
AppVersion={#AppVersion}
AppVerName=Recenter {#AppVersion}
DefaultDirName={autopf}\Recenter
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
DisableProgramGroupPage=yes
DisableDirPage=yes
OutputDir=..\dist\windows
OutputBaseFilename=Recenter-Setup-{#AppVersion}
SetupIconFile=..\src\EyeRest.App\Recenter.ico
UninstallDisplayIcon={app}\Recenter.exe
WizardStyle=modern
; Recenter only hides when its window is closed, so it is stopped in [Code] instead.
CloseApplications=no

[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"

[Files]
Source: "{#Source}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Recenter"; Filename: "{app}\Recenter.exe"
Name: "{autodesktop}\Recenter"; Filename: "{app}\Recenter.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Recenter.exe"; Description: "{cm:LaunchProgram,Recenter}"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

{ Any copy, not just the installed one: while one runs, starting another only opens its window. }
procedure StopRecenter;
var
  Code: Integer;
begin
  if Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM Recenter.exe', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then
    Sleep(2000);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRecenter;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep <> usUninstall then exit;
  StopRecenter;
  { The app writes its own "Start with Windows" entry. Leave it if it points to another copy. }
  if RegQueryStringValue(HKCU, RunKey, 'Recenter', Command) and (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Command)) > 0) then
    RegDeleteValue(HKCU, RunKey, 'Recenter');
end;
