; Builds ChatBarSetup.exe. Installs for the current user, so it needs no administrator.
#define AppVersion GetVersionNumbersString("ChatBar\bin\Release\net48\ChatBar.exe")

[Setup]
AppId={{6C0B5C0B-3F0E-4E0B-9B7B-6D1E5B0F2C71}
AppName=Chat Bar
AppVersion={#AppVersion}
AppPublisher=hyunjun1234
AppPublisherURL=https://github.com/hyunjun1234/Chat-bar
DefaultDirName={autopf}\Chat Bar
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.18362
OutputDir=.
OutputBaseFilename=ChatBarSetup
SetupIconFile=ChatBar\ChatBar.ico
UninstallDisplayIcon={app}\ChatBar.exe
UninstallDisplayName=Chat Bar
CloseApplications=no
WizardStyle=modern

[Languages]
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"

[Tasks]
Name: "startmenu"; Description: "시작 메뉴에 Chat Bar 추가"

[InstallDelete]
; Added by an earlier installation, not wanted any more.
Type: files; Name: "{autoprograms}\Chat Bar.lnk"; Tasks: not startmenu

[Files]
Source: "ChatBar\bin\Release\net48\*"; DestDir: "{app}"; Excludes: "*.xml,*.pdb"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Chat Bar"; Filename: "{app}\ChatBar.exe"; Tasks: startmenu

[Registry]
; Written by the app itself. Listed here so that uninstalling removes it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "ChatBar"; Flags: uninsdeletevalue dontcreatekey

Root: HKCU; Subkey: "Software\Classes\AppUserModelId\hyunjun1234.ChatBar"; Flags: uninsdeletekey dontcreatekey

[Run]
Filename: "{app}\ChatBar.exe"; Description: "Chat Bar 실행"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\ChatBar.exe"; Parameters: "--quit"; RunOnceId: "Quit"

[UninstallDelete]
; The Google sign-in, the log and the window position.
Type: filesandordirs; Name: "{localappdata}\ChatBar"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  if FileExists(ExpandConstant('{app}\ChatBar.exe')) then
    Exec(ExpandConstant('{app}\ChatBar.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
  Attempt: Integer;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  { The browser inside Chat Bar ends a moment later than Chat Bar and keeps its files open until then. }
  Data := ExpandConstant('{localappdata}\ChatBar');
  for Attempt := 1 to 50 do
  begin
    if not DirExists(Data) then Exit;
    if not DelTree(Data, True, True, True) then Sleep(200);
  end;
end;
