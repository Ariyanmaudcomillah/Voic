; Inno Setup 6 Script for Universal Voice Typing
; Compatible with Windows 7 SP1 (6.1sp1), Windows 8, 8.1, 10, and 11
; Does NOT bundle Whisper speech models (downloaded on-demand by the user)

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#ifndef MyArch
  #define MyArch "x64"
#endif
#ifndef MySourceDir
  #define MySourceDir "..\dist\x64\Release\App"
#endif

[Setup]
AppId={{9B2A8E41-5D1B-4C7A-9F3E-71D5B8E10A42}
AppName=Universal Voice Typing
AppVersion={#MyAppVersion}
AppVerName=Universal Voice Typing {#MyAppVersion}
AppPublisher=Maulana Mahmudul Hasan Arman
AppPublisherURL=https://github.com/
AppMutex=Local\UniversalVoiceTyping_SingleInstance_Mutex
CloseApplications=yes
RestartApplications=no
DefaultDirName={localappdata}\Programs\UniversalVoiceTyping
DefaultGroupName=Universal Voice Typing
AllowNoIcons=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
MinVersion=6.1sp1
#if MyArch == "x64"
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
#endif
SetupIconFile=..\src\UniversalVoiceTyping.App\Assets\Icons\app-icon.ico
UninstallDisplayIcon={app}\UniversalVoiceTyping.exe
UninstallDisplayName=Universal Voice Typing
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
OutputBaseFilename=UniversalVoiceTyping-{#MyAppVersion}-win-{#MyArch}-Setup
LicenseFile=..\LICENSE

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#MySourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Universal Voice Typing"; Filename: "{app}\UniversalVoiceTyping.exe"
Name: "{group}\{cm:UninstallProgram,Universal Voice Typing}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Universal Voice Typing"; Filename: "{app}\UniversalVoiceTyping.exe"; Tasks: desktopicon

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\UniversalVoiceTyping"
Type: filesandordirs; Name: "{app}"

[Run]
Filename: "{app}\UniversalVoiceTyping.exe"; Description: "{cm:LaunchProgram,Universal Voice Typing}"; Flags: nowait postinstall skipifsilent

[Code]
function IsDotNet48Installed(): Boolean;
var
  release: Cardinal;
begin
  Result := False;
  if RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', release) then
  begin
    // 528040 = .NET Framework 4.8 on Windows 10 May 2019 Update
    // 528049 = .NET Framework 4.8 on other OS (Windows 7 SP1 / 8 / 8.1 / 10)
    Result := (release >= 528040);
  end;
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  if not IsDotNet48Installed() then
  begin
    if MsgBox(
      'Microsoft .NET Framework 4.8 was not detected on this computer.' + #13#10 +
      'On Windows 7 SP1, Windows 8, or Windows 8.1, please install .NET Framework 4.8 from Microsoft before running Universal Voice Typing.' + #13#10#13#10 +
      'Do you want to continue installation anyway?',
      mbConfirmation, MB_YESNO) = IDNO then
    begin
      Result := False;
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
  Cleaned: Boolean;
begin
  if CurUninstallStep = usUninstall then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM UniversalVoiceTyping.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
  if CurUninstallStep = usPostUninstall then
  begin
    Cleaned := RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'UniversalVoiceTyping');
    Cleaned := DelTree(ExpandConstant('{localappdata}\UniversalVoiceTyping'), True, True, True);
    Cleaned := DelTree(ExpandConstant('{app}'), True, True, True);
  end;
end;
