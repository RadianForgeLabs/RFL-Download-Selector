; ==============================================================================
; RFL Download Selector — Inno Setup 6 Installer Script
; Organization: RADIANFORGELABS / RFL Studios
; License: GPL-3.0-only
; ==============================================================================

#define MyAppName "RFL Download Selector"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "RADIANFORGELABS — RFL Studios"
#define MyAppExeName "RFL.DownloadSelector.exe"
#define MyHostExeName "RFL.DownloadSelector.Host.exe"
#define MyHostName "com.rfl.download_selector"
#define MyDevExtId "necpkebhplaolkapnohkkdmncjoegdde"
; Set this to your 32-char Chrome Web Store Extension ID once published to enable automatic Chrome Store installation via registry:
#define MyProdExtId ""

[Setup]
AppId={{8F2A1A4C-9C6E-4B18-8E5D-6F34B8D5C110}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\RFL Download Selector
DefaultGroupName=RFL Download Selector
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\dist\installer
OutputBaseFilename=RFLDownloadSelector-Setup-{#MyAppVersion}-win-x64
SetupIconFile=..\src\RFL.DownloadSelector.App\Assets\rfl-icon.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\{#MyAppExeName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "chromeext"; Description: "Install / set up the RFL Chrome Extension in Google Chrome (bundled in installer)"; GroupDescription: "Browser Integration:"

[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Point Chrome Native Messaging Host directly to the installed manifest JSON (written during post-install)
Root: HKCU; Subkey: "Software\Google\Chrome\NativeMessagingHosts\{#MyHostName}"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyHostName}.json"; Flags: uninsdeletekey

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
function EscapeJsonPath(const Value: string): string;
begin
  Result := Value;
  StringChangeEx(Result, '\', '\\', True);
  StringChangeEx(Result, '"', '\"', True);
end;

procedure WriteNativeHostManifest;
var
  ManifestPath: string;
  HostExePath: string;
  Origins: string;
  Json: string;
begin
  ManifestPath := ExpandConstant('{app}\{#MyHostName}.json');
  HostExePath := EscapeJsonPath(ExpandConstant('{app}\{#MyHostExeName}'));

  Origins := '    "chrome-extension://{#MyDevExtId}/"';
  if '{#MyProdExtId}' <> '' then
  begin
    Origins := Origins + ',' + #13#10 + '    "chrome-extension://{#MyProdExtId}/"';
  end;

  Json :=
    '{' + #13#10 +
    '  "name": "{#MyHostName}",' + #13#10 +
    '  "description": "RFL Download Selector Windows Native Messaging Host (RADIANFORGELABS / RFL Studios)",' + #13#10 +
    '  "path": "' + HostExePath + '",' + #13#10 +
    '  "type": "stdio",' + #13#10 +
    '  "allowed_origins": [' + #13#10 +
    Origins + #13#10 +
    '  ]' + #13#10 +
    '}';

  SaveStringToFile(ManifestPath, Json, False);
end;

function FindChromeExecutable: string;
var
  Candidates: array[0..2] of string;
  I: Integer;
begin
  Candidates[0] := ExpandConstant('{localappdata}\Google\Chrome\Application\chrome.exe');
  Candidates[1] := ExpandConstant('{pf}\Google\Chrome\Application\chrome.exe');
  Candidates[2] := ExpandConstant('{pf32}\Google\Chrome\Application\chrome.exe');
  Result := '';
  for I := 0 to 2 do
  begin
    if FileExists(Candidates[I]) then
    begin
      Result := Candidates[I];
      Exit;
    end;
  end;
end;

procedure SetupBakedChromeExtension;
var
  ChromeExe: string;
  ExtDir: string;
  ResultCode: Integer;
  StoreSubKey: string;
begin
  ExtDir := ExpandConstant('{app}\extension');
  ChromeExe := FindChromeExecutable;

  if '{#MyProdExtId}' <> '' then
  begin
    StoreSubKey := 'Software\Google\Chrome\Extensions\{#MyProdExtId}';
    RegWriteStringValue(HKEY_CURRENT_USER, StoreSubKey, 'update_url', 'https://clients2.google.com/service/update2/crx');
    if not WizardSilent then
    begin
      MsgBox('RFL Download Selector has registered the Chrome Web Store extension for Google Chrome.' + #13#10 +
             'Restart or open Google Chrome to approve and enable the extension.', mbInformation, MB_OK);
    end;
    Exit;
  end;

  if not WizardSilent then
  begin
    if MsgBox('The RFL Chrome Extension files are bundled at:' + #13#10 + ExtDir + #13#10 + #13#10 +
              'Because this build uses the local unpacked extension package, Chrome requires you to load it once:' + #13#10 +
              '1. Enable "Developer mode" (top right on chrome://extensions)' + #13#10 +
              '2. Click "Load unpacked" and choose the extension folder' + #13#10 + #13#10 +
              'Open Google Chrome Extensions page and the bundled extension folder now?', mbConfirmation, MB_YESNO) = IDYES then
    begin
      if ChromeExe <> '' then
      begin
        Exec(ChromeExe, 'chrome://extensions', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
      end;
      Exec('explorer.exe', '"' + ExtDir + '"', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    WriteNativeHostManifest;
    if WizardIsTaskSelected('chromeext') then
    begin
      SetupBakedChromeExtension;
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  UserDataDir: string;
  StoreSubKey: string;
begin
  if CurUninstallStep = usUninstall then
  begin
    if '{#MyProdExtId}' <> '' then
    begin
      StoreSubKey := 'Software\Google\Chrome\Extensions\{#MyProdExtId}';
      RegDeleteKeyIncludingSubkeys(HKEY_CURRENT_USER, StoreSubKey);
    end;

    UserDataDir := ExpandConstant('{localappdata}\RADIANFORGELABS\RFLDownloadSelector');
    if DirExists(UserDataDir) then
    begin
      if MsgBox('Do you want to remove your saved RFL Download Selector preferences and local logs?' + #13#10 +
                '(Click No to preserve settings for future upgrades.)', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(UserDataDir, True, True, True);
      end;
    end;
  end;
end;
