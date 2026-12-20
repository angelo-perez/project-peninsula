; Inno Setup script for Peninsula. Build it from the repo root after publishing:
;
;   dotnet publish src/Peninsula.App -c Release -r win-x64 --self-contained true -o publish/win-x64
;   ISCC /DAppVersion=0.1.0 installer\Peninsula.iss
;
; The installer is written to publish\Peninsula-Setup-<version>-win-x64.exe. It installs for the current user
; only (no administrator prompt), adds a Start menu shortcut and an uninstaller, and can start Peninsula when
; you sign in. Your settings (%APPDATA%\Peninsula) are never touched by install or uninstall.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-x64"
#endif

#define AppName "Peninsula"
#define AppExe "Peninsula.exe"

[Setup]
; Never change this GUID: it is how Windows (and later versions of this installer) recognise the installed app.
AppId={{B7C2D6E4-3F0A-4C55-9E21-6A1D8F4B0C97}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Project Peninsula
AppPublisherURL=https://github.com/angelo-perez/project-peninsula
AppSupportURL=https://github.com/angelo-perez/project-peninsula/issues
AppUpdatesURL=https://github.com/angelo-perez/project-peninsula/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\publish
OutputBaseFilename=Peninsula-Setup-{#AppVersion}-win-x64
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\src\Peninsula.App\Assets\peninsula.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Peninsula takes a named mutex while it runs, so Setup can ask you to close it instead of failing on locked files.
#ifndef Testing
AppMutex=Local\Peninsula.SingleInstance
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startup"; Description: "Start {#AppName} when I sign in to Windows"; Flags: unchecked
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; The same value the app's own "Start with Windows" setting writes, so the two always agree.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; \
    ValueData: """{app}\{#AppExe}"""; Tasks: startup; Flags: uninsdeletevalue
; Whatever turned autostart on, uninstalling turns it off.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#AppName}"; \
    Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent
; An update started by Peninsula itself runs Setup silently (see UpdateService); bring the app back afterwards.
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: WizardSilent

[UninstallDelete]
; The web view's cache only; settings stay in %APPDATA%\Peninsula.
Type: filesandordirs; Name: "{localappdata}\Peninsula\WebView2"

[Code]
// Peninsula draws its UI in the Microsoft Edge WebView2 Runtime: part of Windows 11 and of current Windows 10.
function WebView2Installed(): Boolean;
var
  Version: String;
begin
  Result :=
    (RegQueryStringValue(HKLM32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0')) or
    (RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0'));
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  if not WebView2Installed() then
    Result := MsgBox(
      'Peninsula needs the Microsoft Edge WebView2 Runtime, and it was not found on this computer.' + #13#10 + #13#10 +
      'It is included with Windows 11 and with up-to-date Windows 10. If Peninsula does not start after installing, ' +
      'get the runtime from https://go.microsoft.com/fwlink/p/?LinkId=2124703' + #13#10 + #13#10 +
      'Install Peninsula anyway?', mbConfirmation, MB_YESNO) = IDYES;
end;
