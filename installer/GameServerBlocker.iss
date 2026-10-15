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

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[Code]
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
begin
  Result := False;

  Form := CreateCustomForm(ScaleX(480), ScaleY(220), False, True);
  try
    Form.Caption := 'GameServer Blocker - Uninstall Options';
    Form.Position := poScreenCenter;

    LblTitle := TNewStaticText.Create(Form);
    LblTitle.Parent := Form;
    LblTitle.Left := ScaleX(20);
    LblTitle.Top := ScaleY(16);
    LblTitle.Width := ScaleX(440);
    LblTitle.Caption := 'GameServer Blocker Uninstall Options';
    LblTitle.Font.Style := [fsBold];
    LblTitle.Font.Size := 10;

    LblPrompt := TNewStaticText.Create(Form);
    LblPrompt.Parent := Form;
    LblPrompt.Left := ScaleX(20);
    LblPrompt.Top := ScaleY(42);
    LblPrompt.Width := ScaleX(440);
    LblPrompt.Caption := 'Select additional cleanup options before removing the application:';

    CbFirewall := TNewCheckBox.Create(Form);
    CbFirewall.Parent := Form;
    CbFirewall.Left := ScaleX(24);
    CbFirewall.Top := ScaleY(76);
    CbFirewall.Width := ScaleX(430);
    CbFirewall.Caption := 'Remove all firewall rules created by GameServer Blocker (reverts blocked regions)';
    CbFirewall.Checked := True;

    CbUserData := TNewCheckBox.Create(Form);
    CbUserData.Parent := Form;
    CbUserData.Left := ScaleX(24);
    CbUserData.Top := ScaleY(108);
    CbUserData.Width := ScaleX(430);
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
    BtnOk.Width := BtnWidth;
    BtnCancel.Width := BtnWidth;

    BtnOk.Left := Form.ClientWidth - ScaleX(BtnWidth + 10 + BtnWidth + 14);
    BtnOk.Top := Form.ClientHeight - ScaleY(26 + 14);
    BtnOk.Height := ScaleY(26);

    BtnCancel.Left := Form.ClientWidth - ScaleX(BtnWidth + 14);
    BtnCancel.Top := Form.ClientHeight - ScaleY(26 + 14);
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
    // Prior to file deletion, clear firewall rules if requested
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
  end
  else if CurUninstallStep = usPostUninstall then
  begin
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
