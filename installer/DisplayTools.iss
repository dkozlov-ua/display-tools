; Display tools setup (Inno Setup 6). package.ps1 compiles it:
;
;   ISCC.exe /DVersion=X.Y.Z /DSourceDir=<staged package> /O<output dir> installer\DisplayTools.iss
;
; It installs per user, without administrator rights, into %LOCALAPPDATA%\Programs\DisplayTools and adds a
; "Display tools" Start menu shortcut and an entry in Settings > Apps > Installed apps. Running a newer setup
; updates that same folder in place, so the shortcut, a taskbar pin and the Start with Windows
; registration (an HKCU Run value pointing at DisplayTools.exe) never need repointing.
;
; "Check for updates" in Display tools' window downloads the release's setup and runs it with
;   /SILENT /SUPPRESSMSGBOXES /NORESTART /relaunch=1
; and exits. The setup waits for that Display tools to let go of its single-instance mutex (it holds its
; files open until then), replaces the files, and starts Display tools again in the tray (--background):
; /relaunch=1 says to, because by the time the setup looks, the Display tools that asked may already be gone.
; See UpdateService.
;
; The unins000.exe the setup leaves beside DisplayTools.exe is how the app tells an installation from a dev
; run (UpdateService.IsInstallation): only an installation updates itself or takes over the Start
; with Windows registration.
;
; Uninstalling deletes the installed files, the shortcut, and the Start with Windows registration
; when it points into the installation. %LOCALAPPDATA%\DisplayTools (settings, logs) is the user's and
; stays.
;
; Keep this file ASCII.

#ifndef Version
  #error Pass the version: /DVersion=X.Y.Z
#endif
#ifndef SourceDir
  #error Pass the staged package: /DSourceDir=<folder holding DisplayTools.exe>
#endif

#define RepoUrl "https://github.com/dkozlov-ua/display-tools"

[Setup]
; Identifies the installation across versions: never change it.
AppId={{5C89F58A-395E-4F56-A72B-268A797E4F67}
AppName=Display tools
AppVersion={#Version}
AppVerName=Display tools {#Version}
AppPublisher=Dmytro Kozlov
AppCopyright=Copyright (c) Dmytro Kozlov
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
VersionInfoVersion={#Version}
VersionInfoProductName=Display tools

; Per user: {autopf} is %LOCALAPPDATA%\Programs here.
PrivilegesRequired=lowest
DefaultDirName={autopf}\DisplayTools
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0

; Display tools is waited for by [Code] below, through its own single-instance mutex, rather than closed
; by Restart Manager: it exits through its own tray Exit (or the update flow), never from outside.
CloseApplications=no
RestartApplications=no

WizardStyle=modern
SetupIconFile=..\src\DisplayTools\app.ico
UninstallDisplayIcon={app}\DisplayTools.exe
UninstallDisplayName=Display tools
OutputBaseFilename=DisplayTools-{#Version}-setup
Compression=lzma2/max
SolidCompression=yes

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Display tools"; Filename: "{app}\DisplayTools.exe"; Comment: "Gamma correction for SDR content in Windows HDR mode"

[Run]
; An update from Display tools, or a setup run over a running Display tools: start it again, in the tray.
Filename: "{app}\DisplayTools.exe"; Parameters: "--background"; Check: ShouldRelaunch; Flags: nowait
Filename: "{app}\DisplayTools.exe"; Description: "Start Display tools"; Check: not ShouldRelaunch; Flags: nowait postinstall skipifsilent

[Code]
const
  { Program.cs: held for the whole life of the tray. }
  InstanceMutex = 'Local\DisplayTools-SingleInstance';
  { The same of Gloam, the app Display tools continues. }
  GloamMutex = 'Local\Gloam-SingleInstance';
  { StartupManager: the Start with Windows registration. }
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunValue = 'DisplayTools';

var
  WasRunning: Boolean;

function ShouldRelaunch: Boolean;
begin
  Result := WasRunning or (ExpandConstant('{param:relaunch|0}') = '1');
end;

{ True once no Display tools holds the mutex, polling for up to Seconds. }
function WaitForExit(Seconds: Integer): Boolean;
var
  I: Integer;
begin
  for I := 1 to Seconds * 4 do
  begin
    if not CheckForMutexes(InstanceMutex) then
    begin
      Result := True;
      Exit;
    end;
    Sleep(250);
  end;
  Result := not CheckForMutexes(InstanceMutex);
end;

{ Display tools holds its files open while it runs. An update from the tray exits right after starting a
  silent setup, so a silent run waits for that; a run by hand asks the user to exit it. }
function DisplayToolsExited(Silent: Boolean): Boolean;
begin
  if Silent then
  begin
    Result := WaitForExit(30);
    Exit;
  end;
  Result := WaitForExit(1);
  while not Result do
  begin
    if MsgBox('Display tools is running. Exit it (right-click its tray icon, Exit), then click Retry.',
              mbError, MB_RETRYCANCEL) <> IDRETRY then
      Exit;
    Result := WaitForExit(5);
  end;
end;

{ Gloam and Display tools would overwrite each other's gamma ramps, so a run by hand asks to exit
  Gloam first. A silent run is an update: it leaves Gloam alone. }
function GloamExited: Boolean;
begin
  Result := WizardSilent or not CheckForMutexes(GloamMutex);
  while not Result do
  begin
    if MsgBox('Gloam is running. Display tools replaces it, and the two cannot run together.' + #13#10#13#10 +
              'Exit Gloam (right-click its tray icon, Exit), then click Retry.',
              mbError, MB_RETRYCANCEL) <> IDRETRY then
      Exit;
    Result := not CheckForMutexes(GloamMutex);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  WasRunning := CheckForMutexes(InstanceMutex);
  if not DisplayToolsExited(WizardSilent) then
    Result := 'Display tools is still running. Exit it from its tray icon, then run the setup again.'
  else if not GloamExited then
    Result := 'Gloam is still running. Exit it from its tray icon, then run the setup again.';
end;

function InitializeUninstall: Boolean;
begin
  Result := DisplayToolsExited(UninstallSilent);
end;

{ The Start with Windows registration goes with the installation it points into, and only then:
  it may point somewhere else entirely. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: String;
begin
  if CurUninstallStep <> usPostUninstall then
    Exit;
  if RegQueryStringValue(HKCU, RunKey, RunValue, Value) and
     (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Value)) > 0) then
    RegDeleteValue(HKCU, RunKey, RunValue);
end;
