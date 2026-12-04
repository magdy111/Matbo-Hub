; Apps Hub installer.
;
; It writes the app into the same layout the Hub uses for its own updates:
;   C:\Program Files\AppsHub\apps\appshub\<version>\
; so a fresh install from this setup and a self-update end up in exactly the same shape,
; and the Hub only has to notice where it is running from.
;
; The Windows App Runtime is not carried inside this file. It is downloaded at install
; time when it is missing, which keeps the installer near 12 MB instead of about 132 MB.

; The workflow sets APPSHUB_VERSION. Using the environment instead of /D keeps the
; version as a plain string, so a value like 0.1.12 cannot be read as a number.
#define MyVersion GetEnv("APPSHUB_VERSION")
#if MyVersion == ""
  #define MyVersion "0.0.0"
#endif

[Setup]
AppId={{6C4A3E52-9F1B-4C77-9D3E-2B0A5E8F71C4}
AppName=Apps Hub
AppVersion={#MyVersion}
AppVerName=Apps Hub {#MyVersion}
AppPublisher=Apps Hub
DefaultDirName={autopf}\AppsHub\apps\appshub\{#MyVersion}
DefaultGroupName=Apps Hub
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\dist
OutputBaseFilename=AppsHub-Setup-{#MyVersion}
SetupIconFile=..\src\AppsHub\Assets\hub.ico
UninstallDisplayIcon={app}\AppsHub.exe
UninstallDisplayName=Apps Hub {#MyVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Apps Hub"; Filename: "{app}\AppsHub.exe"; WorkingDir: "{app}"; IconFilename: "{app}\AppsHub.exe"; Comment: "Apps Hub"

[Run]
; curl.exe ships with Windows 10 1803 and later. No script block here on purpose:
; a brace inside a [Run] parameter would be read as the start of an Inno constant.
Filename: "curl.exe"; Parameters: "-fsSL --retry 2 -o ""{tmp}\WindowsAppRuntimeInstall-x64.exe"" ""https://aka.ms/windowsappsdk/2.7/2.7.0/windowsappruntimeinstall-x64.exe"""; StatusMsg: "Downloading the Windows App Runtime (about 120 MB, one time)..."; Flags: runhidden waituntilterminated; Check: NeedRuntime
Filename: "{tmp}\WindowsAppRuntimeInstall-x64.exe"; Parameters: "--quiet"; StatusMsg: "Installing the Windows App Runtime..."; Flags: runhidden waituntilterminated; Check: NeedRuntime
; Registering the helper here is what makes the first update quiet: the setup is already
; elevated, so the task is created with no extra prompt, and Settings can put it back later.
Filename: "{app}\AppsHub.exe"; Parameters: "--helper-register --quiet"; StatusMsg: "Setting up quiet updates..."; Flags: runhidden waituntilterminated
Filename: "{app}\AppsHub.exe"; Description: "Start Apps Hub"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{autopf}\AppsHub\apps\appshub"
Type: filesandordirs; Name: "{localappdata}\AppsHub"

[Messages]
UninstalledAll=Apps Hub was removed.%n%nFolders that Apps Hub created for other apps were left in place.

[Code]
function NeedRuntime(): Boolean;
var
  ResultCode: Integer;
  Params: String;
begin
  Params := '-NoProfile -ExecutionPolicy Bypass -Command "exit [int](-not (Get-AppxPackage -Name ''Microsoft.WindowsAppRuntime.2.7*''))"';
  Result := not (Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0));
end;
