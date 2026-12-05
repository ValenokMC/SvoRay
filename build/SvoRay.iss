; Inno Setup script for the single SvoRay installer.
;
; Build it with build\BuildInstaller.ps1, which publishes a clean tree first and
; then calls:
;   ISCC.exe /DAppVersion=0.6.4 /DSourceDir=<publish dir> build\SvoRay.iss
;
; The application requires administrator rights at runtime because TUN does, so the
; installer is elevated too and installs per machine into Program Files.

#ifndef AppVersion
  #define AppVersion "0.6.4"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\SvoRay-" + AppVersion + "-win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#define AppName "SvoRay"
#define AppExe "SvoRay.exe"
#define AppPublisher "SvoRay"

[Setup]
; Keep this GUID stable forever: it is what lets a new build upgrade an old one in place.
AppId={{2F7C43A9-56D1-4B08-B3E7-1C9A5D40E2B6}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; No folder choice: the cores run elevated from {app}\bin, so {app} must be a folder only an
; administrator can change. A folder like C:\SvoRay would inherit write access for every user
; from C:\. An update keeps the folder of the earlier install; SetProgramFolderAcl below locks it.
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
ArchitecturesAllowed=x64os
OutputDir={#OutputDir}
OutputBaseFilename={#AppName}-{#AppVersion}-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
LicenseFile=..\LICENSE
; Ask Windows to shut the running client down before files are replaced.
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[InstallDelete]
; Only the cores of this build may stay in bin: SvoRay starts the first core name it finds there
; and the kill switch lets every program in it past, so an old or extra EXE must not survive.
Type: filesandordirs; Name: "{app}\bin"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Stops SvoRay's own processes (and nobody else's) before files are replaced or removed: once from
; Setup's temporary folder before an install, and from {app} (which only administrators can change)
; before an uninstall.
Source: "Stop-SvoRayProcesses.ps1"; Flags: dontcopy
Source: "Stop-SvoRayProcesses.ps1"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
; Start menu only. No desktop shortcut is created by default.
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Run]
; runascurrentuser is required, not optional. A postinstall entry runs as the user who
; started Setup, without elevation, and Inno launches it with CreateProcess - which cannot
; raise a UAC prompt. The client manifest asks for requireAdministrator, so without this
; flag the launch fails with error 740. The flag reuses the token Setup already has, so the
; user is not asked to confirm UAC a second time.
Filename: "{app}\{#AppExe}"; Description: "Запустить {#AppName}"; Flags: nowait postinstall skipifsilent runascurrentuser
; An update started from SvoRay itself runs /SILENT and passes /LAUNCH=1: bring the new version back.
Filename: "{app}\{#AppExe}"; Flags: nowait skipifnotsilent runascurrentuser; Check: LaunchAfterSilentUpdate

[UninstallDelete]
; Anything the app generated inside its own program folder.
Type: filesandordirs; Name: "{app}\bin"
Type: dirifempty; Name: "{app}"

[Messages]
russian.WelcomeLabel2=Будет установлен [name/ver].%n%nПриложению нужны права администратора: режим TUN без них не работает.%n%nСборка не подписана коммерческим сертификатом, поэтому Windows SmartScreen может показать предупреждение «Неизвестный издатель».

[Code]
const
  UserDataFolder = 'SvoRay';

function GetFileAttributes(lpFileName: string): DWORD;
  external 'GetFileAttributesW@kernel32.dll stdcall';

procedure StopSvoRay(const Script: string);
var
  ResultCode: Integer;
begin
  // The client holds a single-instance handle named after its own path, so Inno's AppMutex
  // cannot be used. The script stops the GUI first, then any core or FreeTurn client it left
  // behind - only programs inside {app}: another program's xray.exe or sing-box.exe keeps running.
  if FileExists(Script) then
  begin
    if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + Script + '" -AppDir "' + ExpandConstant('{app}') + '"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      Log('Stopping SvoRay failed to start: ' + IntToStr(ResultCode));
  end
  else
    Log('Stopping SvoRay skipped: ' + Script + ' is missing');
  Sleep(1200);
end;

procedure RemoveAutostart();
var
  ResultCode: Integer;
begin
  // "Start with Windows" is a scheduled task named SvoRayAutoRun_<hash of the folder>. Remove
  // it with the program, or Windows would try to start a missing file at every logon.
  Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "Get-ScheduledTask -TaskName ''SvoRayAutoRun_*'' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure RunIcacls(const Params: string);
var
  ResultCode: Integer;
begin
  if not Exec(ExpandConstant('{sys}\icacls.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode)
     or (ResultCode <> 0) then
    Log('icacls ' + Params + ' failed: ' + IntToStr(ResultCode));
end;

procedure SetProgramFolderAcl();
var
  App: string;
begin
  // SvoRay runs elevated and starts the cores from {app}\bin, so nobody but an administrator may
  // change anything under {app}: Administrators and SYSTEM full control, Users read and run,
  // nothing inherited from the parent (which may grant users write access), Administrators as
  // owner (an owner can always rewrite the DACL). SvoRay itself refuses to start a core from a
  // folder that is still writable (SvoRayCoreGuard).
  App := ExpandConstant('{app}');
  RunIcacls('"' + App + '" /setowner *S-1-5-32-544 /T /C /Q');
  RunIcacls('"' + App + '" /inheritance:r /grant:r *S-1-5-32-544:(OI)(CI)F *S-1-5-18:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX /C /Q');
  RunIcacls('"' + App + '\*" /reset /T /C /Q');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    SetProgramFolderAcl();
end;

function LaunchAfterSilentUpdate(): Boolean;
begin
  Result := ExpandConstant('{param:LAUNCH|0}') = '1';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  ExtractTemporaryFile('Stop-SvoRayProcesses.ps1');
  StopSvoRay(ExpandConstant('{tmp}\Stop-SvoRayProcesses.ps1'));
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopSvoRay(ExpandConstant('{app}\Stop-SvoRayProcesses.ps1'));
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataPath: string;
begin
  if CurUninstallStep = usUninstall then
    RemoveAutostart();

  if CurUninstallStep <> usPostUninstall then
    Exit;

  // The data of the account that runs the uninstall, and only on an explicit choice below.
  DataPath := ExpandConstant('{localappdata}\' + UserDataFolder);
  if not DirExists(DataPath) then
    Exit;
  // A link there (made by any program of the user) would point DelTree, which runs as
  // administrator, at a folder elsewhere.
  if (GetFileAttributes(DataPath) and FILE_ATTRIBUTE_REPARSE_POINT) <> 0 then
  begin
    Log('Not removing ' + DataPath + ': it is a link');
    Exit;
  end;

  // Settings, subscriptions and profiles are only removed on an explicit choice.
  if MsgBox('Удалить настройки, подписки и профили SvoRay?' + #13#10 +
            'Нажмите «Нет», чтобы сохранить их для повторной установки.' + #13#10#13#10 +
            DataPath,
            mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    DelTree(DataPath, True, True, True);
end;
