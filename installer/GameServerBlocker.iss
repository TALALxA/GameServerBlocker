; GameServer Blocker - Inno Setup 6 Installer Script
; Developer & Publisher: Talal
; Application: GameServer Blocker

#define MyAppName "GameServer Blocker"
#define MyAppVersion "1.0.2"
#define MyAppPublisher "Talal"
#define MyAppExeName "GameServerBlocker.exe"
#define MyElevatedExeName "GameServerBlocker.Elevated.exe"

[Setup]
AppId={{9D423F8B-B65B-4B6A-9EE8-8A3A8A9E3C12}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://github.com/TALALxA/GameServerBlocker
AppSupportURL=https://github.com/TALALxA/GameServerBlocker/issues
AppUpdatesURL=https://github.com/TALALxA/GameServerBlocker/releases
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} Setup
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCopyright=Copyright (C) 2026 {#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
OutputDir=..\dist
OutputBaseFilename=GameServer Blocker v{#MyAppVersion}
SetupIconFile=..\src\GameServerBlocker.App\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=no
RestartApplications=no
DisableProgramGroupPage=yes
UninstallDisplayName={#MyAppName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

; Note: "Start with Windows" is intentionally not an installer task. The installer runs elevated
; (possibly as a different admin account), so writing to HKCU here could target the wrong user.
; The application's Settings toggle owns the startup entry and always writes the real user's hive.

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\src\GameServerBlocker.App\Assets\app.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[Code]
const
  WM_SETICON = $0080;

function ExtractIconEx(lpszFile: String; nIconIndex: Integer; out phiconLarge: LongWord; out phiconSmall: LongWord; nIcons: Cardinal): Cardinal;
external 'ExtractIconExW@shell32.dll stdcall';

function SendMessage(hWnd: HWND; Msg: UINT; wParam: LongWord; lParam: LongWord): LongWord;
external 'SendMessageW@user32.dll stdcall';

function DestroyIcon(hIcon: LongWord): Boolean;
external 'DestroyIcon@user32.dll stdcall';

function PostMessage(hWnd: HWND; Msg: UINT; wParam: LongWord; lParam: LongWord): Boolean;
external 'PostMessageW@user32.dll stdcall';

function RegisterWindowMessage(lpString: String): UINT;
external 'RegisterWindowMessageW@user32.dll stdcall';

procedure StopRunningGameServerBlocker();
var
  MsgId: UINT;
  ResultCode: Integer;
begin
  // 1. Broadcast graceful exit message to running GameServerBlocker instances
  MsgId := RegisterWindowMessage('GameServerBlocker_Exit_Message');
  if MsgId <> 0 then
  begin
    PostMessage(HWND_BROADCAST, MsgId, 0, 0);
    Sleep(500);
  end;

  // 2. Failsafe: Terminate any remaining client or elevated worker instances
  Exec('taskkill.exe', '/F /T /IM GameServerBlocker.exe /IM GameServerBlocker.Elevated.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(250);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  StopRunningGameServerBlocker();
end;

var
  RemoveFirewallRules: Boolean;
  DeleteUserData: Boolean;

function InitializeUninstall(): Boolean;
var
  Form: TSetupForm;
  LblTitle: TNewStaticText;
  LblPrompt: TNewStaticText;
  CbFirewall: TNewCheckBox;
  CbUserData: TNewCheckBox;
  BtnOk: TNewButton;
  BtnCancel: TNewButton;
  BtnWidth: Integer;
  AppDir, ExePath, IcoPath: String;
  hLarge, hSmall: LongWord;
  TextLeft, TextWidth: Integer;
begin
  Result := False;

  Form := CreateCustomForm(ScaleX(500), ScaleY(205), False, True);
  try
    Form.Caption := 'GameServer Blocker - Uninstall Options';
    Form.Position := poScreenCenter;

    // Load and apply application icon to title bar
    AppDir := ExpandConstant('{app}');
    ExePath := AppDir + '\{#MyAppExeName}';
    IcoPath := AppDir + '\app.ico';
    hLarge := 0;
    hSmall := 0;

    if FileExists(ExePath) then
    begin
      ExtractIconEx(ExePath, 0, hLarge, hSmall, 1);
    end;

    if (hLarge = 0) and FileExists(IcoPath) then
    begin
      ExtractIconEx(IcoPath, 0, hLarge, hSmall, 1);
    end;

    if hLarge = 0 then
    begin
      ExtractIconEx(ExpandConstant('{uninstallexe}'), 0, hLarge, hSmall, 1);
    end;

    // Set title bar icon
    if hSmall <> 0 then
      SendMessage(Form.Handle, WM_SETICON, 0, hSmall);
    if hLarge <> 0 then
      SendMessage(Form.Handle, WM_SETICON, 1, hLarge);

    TextLeft := ScaleX(22);
    TextWidth := Form.ClientWidth - TextLeft - ScaleX(22);

    LblTitle := TNewStaticText.Create(Form);
    LblTitle.Parent := Form;
    LblTitle.Left := TextLeft;
    LblTitle.Top := ScaleY(18);
    LblTitle.Width := TextWidth;
    LblTitle.Caption := 'GameServer Blocker Uninstall Options';
    LblTitle.Font.Style := [fsBold];
    LblTitle.Font.Size := 10;

    LblPrompt := TNewStaticText.Create(Form);
    LblPrompt.Parent := Form;
    LblPrompt.Left := TextLeft;
    LblPrompt.Top := ScaleY(44);
    LblPrompt.Width := TextWidth;
    LblPrompt.Caption := 'Select additional cleanup options before removing the application:';

    CbFirewall := TNewCheckBox.Create(Form);
    CbFirewall.Parent := Form;
    CbFirewall.Left := TextLeft;
    CbFirewall.Top := ScaleY(74);
    CbFirewall.Width := TextWidth;
    CbFirewall.Caption := 'Remove all firewall rules created by GameServer Blocker (reverts blocked regions)';
    CbFirewall.Checked := True;

    CbUserData := TNewCheckBox.Create(Form);
    CbUserData.Parent := Form;
    CbUserData.Left := TextLeft;
    CbUserData.Top := ScaleY(104);
    CbUserData.Width := TextWidth;
    CbUserData.Caption := 'Delete application logs and saved settings (%LOCALAPPDATA%\GameServerBlocker)';
    CbUserData.Checked := True;

    BtnOk := TNewButton.Create(Form);
    BtnOk.Parent := Form;
    BtnOk.Caption := 'Uninstall';
    BtnOk.ModalResult := mrOk;
    BtnOk.Default := True;

    BtnCancel := TNewButton.Create(Form);
    BtnCancel.Parent := Form;
    BtnCancel.Caption := 'Cancel';
    BtnCancel.ModalResult := mrCancel;
    BtnCancel.Cancel := True;

    BtnWidth := Form.CalculateButtonWidth([BtnOk.Caption, BtnCancel.Caption]);
    if BtnWidth < ScaleX(85) then
      BtnWidth := ScaleX(85);
    BtnOk.Width := BtnWidth;
    BtnCancel.Width := BtnWidth;

    BtnCancel.Left := Form.ClientWidth - BtnWidth - ScaleX(22);
    BtnCancel.Top := Form.ClientHeight - ScaleY(26 + 18);
    BtnCancel.Height := ScaleY(26);

    BtnOk.Left := BtnCancel.Left - BtnWidth - ScaleX(10);
    BtnOk.Top := Form.ClientHeight - ScaleY(26 + 18);
    BtnOk.Height := ScaleY(26);

    if Form.ShowModal = mrOk then
    begin
      RemoveFirewallRules := CbFirewall.Checked;
      DeleteUserData := CbUserData.Checked;
      Result := True;
    end
    else
    begin
      Result := False;
    end;
  finally
    if hLarge <> 0 then
      DestroyIcon(hLarge);
    if hSmall <> 0 then
      DestroyIcon(hSmall);
    Form.Free;
  end;
end;

const
  RunKeyPath = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StartupApprovedKeyPath = 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run';
  ShellFoldersKeyPath = 'Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders';
  StartupValueName = 'GameServerBlocker';

function IsUserProfileSid(const Sid: String): Boolean;
begin
  // Local/domain accounts (S-1-5-21-*) and Microsoft/Azure AD accounts (S-1-12-1-*); skip *_Classes hives
  Result := ((Pos('S-1-5-21-', Sid) = 1) or (Pos('S-1-12-1-', Sid) = 1))
            and (Pos('_Classes', Sid) = 0);
end;

procedure RemoveStartupEntriesForAllUsers();
var
  Sids: TArrayOfString;
  I: Integer;
begin
  // The uninstaller may be elevated as a different account than the real user, so HKCU is not reliable.
  // Remove the startup values from every loaded user hive (best effort; missing values are ignored).
  if RegGetSubkeyNames(HKU, '', Sids) then
  begin
    for I := 0 to GetArrayLength(Sids) - 1 do
    begin
      if IsUserProfileSid(Sids[I]) then
      begin
        RegDeleteValue(HKU, Sids[I] + '\' + RunKeyPath, StartupValueName);
        RegDeleteValue(HKU, Sids[I] + '\' + StartupApprovedKeyPath, StartupValueName);
      end;
    end;
  end;
end;

function GetInteractiveUserSid(): String;
var
  TempFile, Params: String;
  ResultCode: Integer;
  Output: AnsiString;
begin
  // Finds the account that owns Explorer in this logon session, i.e. the user who started the uninstall.
  Result := '';
  TempFile := ExpandConstant('{tmp}\gsb_interactive_user.txt');
  DeleteFile(TempFile);

  Params := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "' +
    '$s=(Get-Process -Id $PID).SessionId; ' +
    '$e=Get-CimInstance Win32_Process | Where-Object { $_.Name -eq ''explorer.exe'' -and $_.SessionId -eq $s } | Select-Object -First 1; ' +
    'if ($e) { (Invoke-CimMethod -InputObject $e -MethodName GetOwnerSid).Sid | Out-File -Encoding ascii -FilePath ''' + TempFile + ''' }"';

  if Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    if LoadStringFromFile(TempFile, Output) then
      Result := Trim(String(Output));
  end;

  DeleteFile(TempFile);
end;

function GetTargetUserDataDir(): String;
var
  Sid, LocalAppData: String;
begin
  LocalAppData := '';
  Sid := GetInteractiveUserSid();
  if (Sid <> '') and IsUserProfileSid(Sid) then
  begin
    if not RegQueryStringValue(HKU, Sid + '\' + ShellFoldersKeyPath, 'Local AppData', LocalAppData) then
      LocalAppData := '';
  end;

  // Fall back to the elevated account's profile (correct when the user is their own admin)
  if LocalAppData = '' then
    LocalAppData := ExpandConstant('{localappdata}');

  Result := AddBackslash(LocalAppData) + 'GameServerBlocker';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
  AppDir: String;
  DataDir: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    // 1. Terminate running UI client so it stops interacting and releases file locks
    StopRunningGameServerBlocker();

    // 2. Prior to file deletion, clear firewall rules if requested
    if RemoveFirewallRules then
    begin
      AppDir := ExpandConstant('{app}');
      if FileExists(AppDir + '\{#MyElevatedExeName}') then
      begin
        Exec(AppDir + '\{#MyElevatedExeName}', '--clear-all', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
      end;
      // Failsafe: Run powershell to remove any remaining GameServerBlocker rules
      Exec('powershell.exe', '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "@(Get-NetFirewallRule -DisplayGroup ''GameServerBlocker'' -ErrorAction SilentlyContinue; Get-NetFirewallRule -DisplayName ''GameServerBlocker*'' -ErrorAction SilentlyContinue) | Remove-NetFirewallRule -ErrorAction SilentlyContinue"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    end;

    // 3. Ensure elevated worker and any residual instances are completely terminated
    StopRunningGameServerBlocker();
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    // Ensure processes are definitely terminated after uninstall
    StopRunningGameServerBlocker();

    // Clean startup Run and Task Manager StartupApproved entries for every loaded user
    RemoveStartupEntriesForAllUsers();

    // After files are removed, wipe the uninstalling user's data if requested
    if DeleteUserData then
    begin
      DataDir := GetTargetUserDataDir();
      if DirExists(DataDir) then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
