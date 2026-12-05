# Upgrade check: proves the new installer upgrades an existing 0.1.31 install in place.
#   pwsh tools/upgrade-check.ps1 -OldSetupUrl <url> -NewSetup <path> [-NewExeName MatboHub.exe]
# Runs on a clean Windows runner: installs the published 0.1.31 setup silently, plants a
# user-data sentinel, installs the new setup silently, then asserts the result.
param(
  [Parameter(Mandatory)] [string] $OldSetupUrl,
  [Parameter(Mandatory)] [string] $NewSetup,
  [string] $NewExeName = 'MatboHub.exe',
  [string] $NewDisplayNameLike = 'Matbo*',
  [string] $NewShortcutName = 'MatboHub',
  [string] $OldDisplayNameLike = 'Apps Hub*'
)
$ErrorActionPreference = 'Stop'
$fail = New-Object System.Collections.Generic.List[string]
function Check([bool]$ok, [string]$what, [string]$detail = '') {
  if ($ok) { Write-Host "PASS  $what" } else { Write-Host "FAIL  $what $detail"; $fail.Add("$what $detail") }
}
function UninstallEntries {
  $roots = @(
    'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
    'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall',
    'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
  )
  foreach ($r in $roots) {
    if (Test-Path $r) {
      Get-ChildItem $r | ForEach-Object { Get-ItemProperty $_.PSPath } |
        Where-Object { $_.DisplayName } |
        Select-Object DisplayName, DisplayVersion, InstallLocation, PSChildName
    }
  }
}
function ShortcutPaths([string]$name) {
  @(
    (Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\$name.lnk"),
    (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$name.lnk")
  )
}
function InstallSilently([string]$path) {
  $p = Start-Process -FilePath $path -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOCANCEL', '/SP-' -Wait -PassThru
  if ($p.ExitCode -ne 0) { throw "installer $path exited $($p.ExitCode)" }
  Start-Sleep -Seconds 5
}

Write-Host '== stage: download the published 0.1.31 setup =='
$old = Join-Path $env:RUNNER_TEMP 'AppsHub-Setup-0.1.31.exe'
Invoke-WebRequest -Uri $OldSetupUrl -OutFile $old -UseBasicParsing
Write-Host '== stage: silent-install 0.1.31 =='
InstallSilently $old
Write-Host '== stage: baseline assertions =='
$oldEntries = UninstallEntries | Where-Object { $_.DisplayName -like $OldDisplayNameLike }
Check ($oldEntries.Count -eq 1) '0.1.31 installs and registers one uninstall entry' "found $($oldEntries.Count): $($oldEntries.DisplayName -join ', ')"
$oldFolder = if ($oldEntries) { $oldEntries[0].InstallLocation } else { 'C:\Program Files\AppsHub' }
$oldExe = Join-Path $oldFolder 'AppsHub.exe'
Check (Test-Path $oldExe) '0.1.31 exe is on disk before the upgrade' $oldExe
$oldShortcut = ShortcutPaths 'Apps Hub' | Where-Object { Test-Path $_ }
Check ($oldShortcut.Count -ge 1) '0.1.31 leaves a Start menu shortcut' ($oldShortcut -join ', ')

Write-Host '== stage: plant user data =='
# 2. plant existing user data, the way a real install would have it
$dataDir = Join-Path $env:LOCALAPPDATA 'AppsHub'
New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
$sentinel = Join-Path $dataDir 'upgrade-check-sentinel.txt'
'kept across the upgrade' | Set-Content -Path $sentinel -Encoding utf8

Write-Host '== stage: silent-install the new build =='
# 3. install the new build over it
InstallSilently (Resolve-Path $NewSetup).Path

Write-Host '== stage: assertions =='
# 4. assert the result
$all = UninstallEntries
$newEntries = $all | Where-Object { $_.DisplayName -like $NewDisplayNameLike }
$leftoverOld = $all | Where-Object { $_.DisplayName -like $OldDisplayNameLike }
Check ($newEntries.Count -eq 1) 'exactly one uninstall entry after the upgrade' "found $($newEntries.Count): $($newEntries.DisplayName -join ', ')"
Check ($leftoverOld.Count -eq 0) 'no old uninstall entry is left' "found $($leftoverOld.DisplayName -join ', ')"
$newFolder = if ($newEntries) { $newEntries[0].InstallLocation } else { '' }
Check ($newFolder -and (Test-Path (Join-Path $newFolder $NewExeName))) 'new exe is present' "$newFolder\$NewExeName"
Check (-not (Test-Path $oldExe)) 'old exe is gone' $oldExe
$newShortcut = ShortcutPaths $NewShortcutName | Where-Object { Test-Path $_ }
Check ($newShortcut.Count -ge 1) 'new Start menu shortcut is present' ($newShortcut -join ', ')
$staleShortcut = ShortcutPaths 'Apps Hub' | Where-Object { Test-Path $_ }
Check ($staleShortcut.Count -eq 0) 'old Start menu shortcut is gone' ($staleShortcut -join ', ')
$oldFolderGone = (-not (Test-Path $oldFolder)) -or ((Get-ChildItem $oldFolder -Force -ErrorAction SilentlyContinue | Measure-Object).Count -eq 0)
Check $oldFolderGone 'old install folder is gone or empty' $oldFolder
Check (Test-Path $sentinel) 'user data folder and its contents survived' $sentinel

if ($fail.Count -gt 0) {
  Write-Host "`n$($fail.Count) check(s) failed:"
  $fail | ForEach-Object { Write-Host " - $_" }
  exit 1
}
Write-Host "`nall upgrade checks passed"
