; GameServer Blocker - Inno Setup 6 Installer Script
; Developer & Publisher: TALAL
; Application: GameServer Blocker

#define MyAppName "GameServer Blocker"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "TALAL"
#define MyAppExeName "GameServerBlocker.exe"
#define MyElevatedExeName "GameServerBlocker.Elevated.exe"

[Setup]
AppId={{9D423F8B-B65B-4B6A-9EE8-8A3A8A9E3C12}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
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
CloseApplications=yes
RestartApplications=no
DisableProgramGroupPage=yes
UninstallDisplayName={#MyAppName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startwithwindows"; Description: "Start GameServer Blocker with Windows (minimized to tray)"; Flags: unchecked

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "GameServerBlocker"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: startwithwindows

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
  WS_CHILD = $40000000;
  WS_VISIBLE = $10000000;
  SS_ICON = $00000003;
  STM_SETICON = $0170;
  WM_SETICON = $0080;

function ExtractIconEx(lpszFile: String; nIconIndex: Integer; out phiconLarge: LongWord; out phiconSmall: LongWord; nIcons: Cardinal): Cardinal;
external 'ExtractIconExW@shell32.dll stdcall';

function SendMessage(hWnd: HWND; Msg: UINT; wParam: LongWord; lParam: LongWord): LongWord;
external 'SendMessageW@user32.dll stdcall';

function CreateWindowEx(dwExStyle: DWORD; lpClassName, lpWindowName: String; dwStyle: DWORD; X, Y, nWidth, nHeight: Integer; hWndParent: HWND; hMenu: LongWord; hInstance: LongWord; lpParam: LongWord): HWND;
external 'CreateWindowExW@user32.dll stdcall';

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
  hIconStatic: HWND;
  TextLeft, TextWidth: Integer;
begin
  Result := False;

  Form := CreateCustomForm(ScaleX(620), ScaleY(235), False, True);
  try
    Form.Caption := 'GameServer Blocker - Uninstall Options';
    Form.Position := poScreenCenter;

    // Load and apply application icon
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

    // Display 32x32 icon inside dialog if extracted
    if hLarge <> 0 then
    begin
      TextLeft := ScaleX(68);
      hIconStatic := CreateWindowEx(0, 'STATIC', '', WS_CHILD or WS_VISIBLE or SS_ICON, ScaleX(20), ScaleY(18), ScaleX(32), ScaleY(32), Form.Handle, 0, 0, 0);
      SendMessage(hIconStatic, STM_SETICON, hLarge, 0);
    end
    else
    begin
      TextLeft := ScaleX(20);
    end;

    TextWidth := Form.ClientWidth - TextLeft - ScaleX(20);

    LblTitle := TNewStaticText.Create(Form);
    LblTitle.Parent := Form;
    LblTitle.Left := TextLeft;
    LblTitle.Top := ScaleY(16);
    LblTitle.Width := TextWidth;
    LblTitle.Caption := 'GameServer Blocker Uninstall Options';
    LblTitle.Font.Style := [fsBold];
    LblTitle.Font.Size := 10;

    LblPrompt := TNewStaticText.Create(Form);
    LblPrompt.Parent := Form;
    LblPrompt.Left := TextLeft;
    LblPrompt.Top := ScaleY(40);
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
    CbUserData.Top := ScaleY(106);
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

    BtnOk.Left := Form.ClientWidth - ScaleX(BtnWidth + 10 + BtnWidth + 20);
    BtnOk.Top := Form.ClientHeight - ScaleY(26 + 16);
    BtnOk.Height := ScaleY(26);

    BtnCancel.Left := Form.ClientWidth - ScaleX(BtnWidth + 20);
    BtnCancel.Top := Form.ClientHeight - ScaleY(26 + 16);
    BtnCancel.Height := ScaleY(26);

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
      Exec('powershell.exe', '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "Get-NetFirewallRule -Name ''GameServerBlocker_*'' -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    end;

    // 3. Ensure elevated worker and any residual instances are completely terminated
    StopRunningGameServerBlocker();
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    // Ensure processes are definitely terminated after uninstall
    StopRunningGameServerBlocker();

    // Clean HKCU startup run and Task Manager StartupApproved entries
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'GameServerBlocker');
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'GameServerBlocker');

    // After files are removed, wipe user data if requested
    if DeleteUserData then
    begin
      DataDir := ExpandConstant('{localappdata}\GameServerBlocker');
      if DirExists(DataDir) then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
