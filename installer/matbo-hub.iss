; Matbo's Hub installer.
;
; It writes the app into the same layout the Hub uses for its own updates:
;   C:\Program Files\MatboHub\apps\matbo-hub\<version>\
; so a fresh install from this setup and a self-update end up in exactly the same shape,
; and the Hub only has to notice where it is running from.
;
; Nothing is carried inside this file except the Hub itself. Both runtimes it needs are
; fetched at install time, and only when they are missing:
;   - .NET 10 Desktop Runtime (about 57 MB): before anything is written, so a machine that
;     cannot get it is left exactly as it was.
;   - Windows App Runtime 2.7 (about 120 MB): after the files are in place.
; A machine that already has them downloads neither, and the Hub's own updates never carry
; them: an update only ever replaces the app, about 12 MB.

; The workflow sets MATBOHUB_VERSION. Using the environment instead of /D keeps the
; version as a plain string, so a value like 0.1.12 cannot be read as a number.
#define MyVersion GetEnv("MATBOHUB_VERSION")
#if MyVersion == ""
  #define MyVersion "0.0.0"
#endif

; The workflow sets MATBOHUB_VARIANT=public for the build handed to other people. It is the
; same installer in every other respect; only the files and the output name differ.
#define Variant GetEnv("MATBOHUB_VARIANT")
#if Variant == "public"
  #define BuildSrc "..\publish-public"
  #define BuildOut "..\dist-public"
  #define OutName "Matbo-Hub-Public-Setup-" + MyVersion
#else
  #define BuildSrc "..\publish"
  #define BuildOut "..\dist"
  #define OutName "Matbo-Hub-Setup-" + MyVersion
#endif

[Setup]
AppId={{6C4A3E52-9F1B-4C77-9D3E-2B0A5E8F71C4}
AppName=Matbo's Hub
AppVersion={#MyVersion}
AppVerName=Matbo's Hub {#MyVersion}
AppPublisher=Matbo's Hub
DefaultDirName={code:HubDir}
DefaultGroupName=Matbo's Hub
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=no
; The old build ran from another folder, so the files Inno would lock-check are not the ones
; that are running. PrepareToInstall ends that exe, and this closes anything holding the new folder.
CloseApplications=yes
RestartApplications=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
InfoBeforeFile=instructions.rtf
OutputDir={#BuildOut}
OutputBaseFilename={#OutName}
SetupIconFile=..\src\MatboHub.Windows\Assets\hub.ico
UninstallDisplayIcon={app}\MatboHub.exe
UninstallDisplayName=Matbo's Hub {#MyVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "instructions.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildSrc}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Matbo's Hub"; Filename: "{app}\MatboHub.exe"; WorkingDir: "{app}"; IconFilename: "{app}\MatboHub.exe"; Comment: "Matbo's Hub"

[Run]
; curl.exe ships with Windows 10 1803 and later. No script block here on purpose:
; a brace inside a [Run] parameter would be read as the start of an Inno constant.
Filename: "curl.exe"; Parameters: "-fsSL --retry 2 -o ""{tmp}\WindowsAppRuntimeInstall-x64.exe"" ""https://aka.ms/windowsappsdk/2.7/2.7.0/windowsappruntimeinstall-x64.exe"""; StatusMsg: "Downloading the Windows App Runtime (about 120 MB, one time)..."; Flags: runhidden waituntilterminated; Check: NeedRuntime
Filename: "{tmp}\WindowsAppRuntimeInstall-x64.exe"; Parameters: "--quiet"; StatusMsg: "Installing the Windows App Runtime..."; Flags: runhidden waituntilterminated; Check: NeedRuntime
; Registering the helper here is what makes the first update quiet: the setup is already
; elevated, so the task is created with no extra prompt, and Settings can put it back later.
Filename: "{app}\MatboHub.exe"; Parameters: "--helper-register --quiet"; StatusMsg: "Setting up quiet updates..."; Flags: runhidden waituntilterminated
Filename: "{app}\MatboHub.exe"; Description: "Start Matbo's Hub"; Flags: nowait postinstall skipifsilent

[InstallDelete]
; This setup keeps the AppId of the build called AppsHub, so it upgrades that installation in
; place. What the old build put down is removed here, so no second icon or folder is left.
; The old Hub's own folder only, never its siblings: Video Assets and the other apps live next to it.
Type: filesandordirs; Name: "{autopf}\AppsHub\apps\appshub"
Type: files; Name: "{userprograms}\Apps Hub.lnk"
Type: files; Name: "{commonprograms}\Apps Hub.lnk"
Type: filesandordirs; Name: "{userprograms}\Apps Hub"
Type: filesandordirs; Name: "{commonprograms}\Apps Hub"
Type: files; Name: "{userdesktop}\Apps Hub.lnk"
Type: files; Name: "{commondesktop}\Apps Hub.lnk"

[UninstallDelete]
Type: filesandordirs; Name: "{autopf}\MatboHub\apps\matbo-hub"
Type: filesandordirs; Name: "{autopf}\AppsHub\apps\matbo-hub"
Type: filesandordirs; Name: "{localappdata}\MatboHub"
Type: filesandordirs; Name: "{localappdata}\AppsHub"

[Messages]
UninstalledAll=Matbo's Hub was removed.%n%nFolders that Matbo's Hub created for other apps were left in place.

[Code]
// Pascal Script: semicolons end statements here, so every comment in this section is a
// double slash. Never a semicolon and never a brace, on any line of [Code].

const
  // The 10.0 channel link Microsoft keeps current. It always points at the newest 10.0
  // patch, so this setup does not have to be rebuilt every time .NET ships one.
  DotNetUrl = 'https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe';

// The folder the other apps already live in on a machine that had the old build, else the new one.
// An empty AppsHub\apps or one holding only the old Hub's own folder does not count, so a machine
// that only had the old Hub moves fully to the new name. Must match Legacy.InstallRootName in the app.
function LegacyRootInUse(): Boolean;
var
  Base: String;
  Rec: TFindRec;
begin
  Result := False;
  Base := ExpandConstant('{autopf}\AppsHub\apps\');
  if FindFirst(Base + '*', Rec) then
  begin
    try
      repeat
        if ((Rec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and (Rec.Name <> '.') and
           (Rec.Name <> '..') and (CompareText(Rec.Name, 'appshub') <> 0) then
          Result := True;
      until Result or (not FindNext(Rec));
    finally
      FindClose(Rec);
    end;
  end;
end;

function HubDir(Param: String): String;
begin
  if LegacyRootInUse() then
    Result := ExpandConstant('{autopf}\AppsHub\apps\matbo-hub\{#MyVersion}')
  else
    Result := ExpandConstant('{autopf}\MatboHub\apps\matbo-hub\{#MyVersion}');
end;

// Ends the old build before anything is replaced. It runs from a different folder than the new
// files, so Inno would not see it. The helper it started is the same exe, so this ends that too.
// The old logon task is removed as well, so it can never start a deleted exe.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM AppsHub.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(ExpandConstant('{sys}\schtasks.exe'), '/Delete /TN "AppsHub\Helper" /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;

function NeedRuntime(): Boolean;
var
  ResultCode: Integer;
  Params: String;
begin
  Params := '-NoProfile -ExecutionPolicy Bypass -Command "exit [int](-not (Get-AppxPackage -Name ''Microsoft.WindowsAppRuntime.2.7*''))"';
  Result := not (Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0));
end;

// True when this machine has no .NET 10 desktop runtime. Microsoft's installers keep one
// value per installed version under this key, and the Hub cannot start without a 10.x one.
function NeedDotNet(): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := True;

  if RegGetValueNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Pos('10.', Names[I]) = 1 then
      begin
        Result := False;
        exit;
      end;
    end;
  end;
end;

// Runs before anything is written to disk, so a machine that cannot get the runtime is left
// exactly as it was, instead of ending up with a Hub that will not start.
procedure InstallDotNetIfNeeded();
var
  ResultCode: Integer;
  Target: String;
  Command: String;
begin
  if not NeedDotNet() then
    exit;

  Target := ExpandConstant('{tmp}\windowsdesktop-runtime-10-win-x64.exe');

  WizardForm.StatusLabel.Caption := 'Downloading the .NET 10 Desktop Runtime (about 57 MB, one time)...';
  WizardForm.Update;

  Command := '-fsSL --retry 3 --retry-delay 2 -o "' + Target + '" "' + DotNetUrl + '"';
  if (not Exec('curl.exe', Command, '', SW_HIDE, ewWaitUntilTerminated, ResultCode)) or
     (ResultCode <> 0) or (not FileExists(Target)) then
  begin
    MsgBox('Matbo''s Hub needs the .NET 10 Desktop Runtime, and it could not be downloaded.' + #13#10#13#10 +
           'Check the connection and run this setup again, or install the runtime once from:' + #13#10 +
           DotNetUrl + #13#10#13#10 +
           'Nothing was installed.', mbError, MB_OK);
    Abort;
  end;

  WizardForm.StatusLabel.Caption := 'Installing the .NET 10 Desktop Runtime...';
  WizardForm.Update;

  // 3010 and 1641 both mean the runtime went in and Windows wants a restart. Not a failure.
  if (not Exec(Target, '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, ResultCode)) or
     ((ResultCode <> 0) and (ResultCode <> 3010) and (ResultCode <> 1641)) then
  begin
    MsgBox('The .NET 10 Desktop Runtime did not install (code ' + IntToStr(ResultCode) + ').' + #13#10#13#10 +
           'Install it once from:' + #13#10 + DotNetUrl + #13#10#13#10 +
           'Then run this setup again. Nothing was installed.', mbError, MB_OK);
    Abort;
  end;

  if NeedDotNet() then
  begin
    MsgBox('The .NET 10 Desktop Runtime reported success, but Windows still does not list it.' + #13#10#13#10 +
           'Restart Windows and run this setup again. Nothing was installed.', mbError, MB_OK);
    Abort;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    InstallDotNetIfNeeded();
  end;

  // Once the old Hub folder is gone, an old install folder with nothing left in it is removed.
  // RemoveDir only removes an empty folder, so a machine where other apps still live there keeps it.
  if CurStep = ssPostInstall then
  begin
    RemoveDir(ExpandConstant('{autopf}\AppsHub\apps'));
    RemoveDir(ExpandConstant('{autopf}\AppsHub'));
  end;

  // The Windows App Runtime installs after the files, so the only thing left is to say so
  // plainly when it did not arrive: otherwise the Hub installs and then refuses to open.
  if CurStep = ssDone then
  begin
    if NeedRuntime() then
    begin
      MsgBox('Matbo''s Hub was installed, but the Windows App Runtime is still missing, so it will not open yet.' + #13#10#13#10 +
             'Install it once from:' + #13#10 +
             'https://aka.ms/windowsappsdk/2.7/2.7.0/windowsappruntimeinstall-x64.exe' + #13#10#13#10 +
             'Then open Matbo''s Hub again.', mbError, MB_OK);
    end;
  end;
end;
