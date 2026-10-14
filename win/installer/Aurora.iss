#ifndef PayloadDir
  #error PayloadDir required
#endif
#ifndef RuntimeInstaller
  #error RuntimeInstaller required
#endif
#ifndef PackageVersion
  #define PackageVersion GetFileVersion(PayloadDir + "\Aurora.exe")
#endif
#ifndef PackageId
  #define PackageId "Aurora.Desktop.Windows"
#endif
#ifndef PackageName
  #define PackageName "Aurora"
#endif
#ifndef RuntimeMutex
  #define RuntimeMutex "Local\ClearDeskDesktopAgent"
#endif

[Setup]
AppId={#PackageId}
AppName={#PackageName}
AppVersion={#PackageVersion}
AppPublisher=Aurora
DefaultDirName={localappdata}\Programs\{#PackageName}
DefaultGroupName={#PackageName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputBaseFilename={#PackageName}-Setup-{#PackageVersion}-win-x64
SetupIconFile=..\src\ClearDesk.Desktop\Assets\Aurora.ico
UninstallDisplayIcon={app}\Aurora.exe
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
DisableWelcomePage=yes
DisableProgramGroupPage=yes
DisableDirPage=no
CloseApplications=no
RestartApplications=no
AppMutex={#RuntimeMutex}
UninstallDisplayName={#PackageName}

[Tasks]
Name: desktopicon; Description: "Desktop shortcut"; Flags: unchecked

[Files]
Source: "{#PayloadDir}\Aurora.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#RuntimeInstaller}"; DestName: "WebView2-x64.exe"; Flags: dontcopy

[Icons]
Name: "{group}\{#PackageName}"; Filename: "{app}\Aurora.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\{#PackageName}"; Filename: "{app}\Aurora.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Aurora.exe"; Description: "Launch {#PackageName}"; Flags: nowait postinstall skipifsilent unchecked

[Code]
function HasWebView2: Boolean;
var Version: String;
begin
  Result := (RegQueryStringValue(HKLM32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) or
    RegQueryStringValue(HKCU32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version)) and
    (Version <> '') and (Version <> '0.0.0.0');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var ExitCode: Integer;
begin
  Result := '';
  if not HasWebView2 then begin
    ExtractTemporaryFile('WebView2-x64.exe');
    if not Exec(ExpandConstant('{tmp}\WebView2-x64.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
      Result := 'Could not start WebView2 installation.'
    else if not HasWebView2 then
      Result := 'WebView2 installation failed. Code: ' + IntToStr(ExitCode);
  end;
end;
