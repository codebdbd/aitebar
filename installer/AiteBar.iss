#define AppName "AiteBar"
#define AppDisplayName "AiteBar"
#define AppPublisher "Codebdbd"
#define AppExeName "AiteBar.exe"
#define AppURL "https://github.com/codebdbd/aitebar"
#ifndef AppVersion
  #define AppVersion "1.16.1"
#endif
#ifndef Runtime
  #define Runtime "win-x64"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish\" + Runtime
#endif

[Setup]
AppId={{0B8E4B6C-6DB0-4E14-9DA1-68A7AAB95571}
AppName={#AppDisplayName}
AppVersion={#AppVersion}
AppVerName={#AppDisplayName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}
AppUpdatesURL={#AppURL}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppDisplayName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
LicenseFile=..\LICENSE
OutputDir=..\artifacts\installer
OutputBaseFilename=AiteBar-Setup-{#Runtime}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppDisplayName} Installer
VersionInfoProductName={#AppDisplayName}
VersionInfoProductVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
UninstallDisplayIcon={app}\{#AppExeName}
DirExistsWarning=no
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
#if Runtime == "win-x64"
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
SetupIconFile=..\AiteBar\Resources\app.ico
AppMutex=Global\AiteBar_Mutex_Unique_String_123
CloseApplications=yes
RestartApplications=no

[InstallDelete]
Type: filesandordirs; Name: "{app}\*"
Type: filesandordirs; Name: "{autopf}\Aite Bar"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
russian.AutoStartTask=Запускать при входе в Windows

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "autostart"; Description: "{cm:AutoStartTask}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppDisplayName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppDisplayName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Aite Bar"; Flags: deletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExeName}"""; Flags: uninsdeletevalue; Tasks: autostart

[Code]
// Mutex for installer itself to prevent multiple instances
const
  InstallerMutexName = 'Global\AiteBar_Installer_Mutex_Unique_456';
var
  InstallerMutex: Integer;

function CreateMutex(lpMutexAttributes: Integer; bInitialOwner: Integer; lpName: string): Integer;
external 'CreateMutexW@kernel32.dll stdcall';
function ReleaseMutex(hMutex: Integer): Integer;
external 'ReleaseMutex@kernel32.dll stdcall';
function CloseHandle(hObject: Integer): Integer;
external 'CloseHandle@kernel32.dll stdcall';
function GetLastError(): Integer;
external 'GetLastError@kernel32.dll stdcall';

const
  INFINITE = $FFFFFFFF;
  WAIT_OBJECT_0 = 0;
  ERROR_ALREADY_EXISTS = 183;

function InitializeSetup(): Boolean;
var
  ErrorCode: Integer;
begin
  // Create installer mutex to prevent multiple instances
  InstallerMutex := CreateMutex(0, 1, InstallerMutexName);
  ErrorCode := GetLastError();
  
  if ErrorCode = ERROR_ALREADY_EXISTS then
  begin
    MsgBox('Инсталлятор AiteBar уже запущен!', mbError, MB_OK);
    Result := False;
    Exit;
  end;
  
  Result := True;
end;

procedure DeinitializeSetup();
begin
  // Release installer mutex
  if InstallerMutex <> 0 then
  begin
    ReleaseMutex(InstallerMutex);
    CloseHandle(InstallerMutex);
  end;
end;

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(AppDisplayName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent



