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
function InstallSilently([string]$path, [string]$displayLike) {
  $leaf = Split-Path $path -Leaf
  Write-Host "== stage: run $leaf =="
  # No -Wait, and bounded waits inside. A silent Inno run can stop on this runner without ever
  # returning, and the first version of this check sat on it for twenty minutes with no clue
  # where. So: wait for the install to be written, end any child the setup launched and waits
  # on, give the setup a bounded time to finish by itself, and only then end it - a setup that
  # fails on its own still fails here. Inno's own log is printed either way, because its last
  # line names the step it stopped at.
  $setupLog = Join-Path $env:RUNNER_TEMP ("setup-" + [IO.Path]::GetFileNameWithoutExtension($path) + ".log")
  if (Test-Path $setupLog) { Remove-Item $setupLog -Force }
  Write-Host "setup log: $setupLog"
  $p = Start-Process -FilePath $path -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOCANCEL', '/SP-', "/LOG=`"$setupLog`"" -PassThru
  $entry = $null
  $pollUntil = (Get-Date).AddMinutes(3)
  while ((Get-Date) -lt $pollUntil) {
    Start-Sleep -Seconds 5
    $entry = UninstallEntries | Where-Object { $_.DisplayName -like $displayLike } | Select-Object -First 1
    if ($entry -or $p.HasExited) { break }
  }
  $entryText = if ($entry) { "found: $($entry.DisplayName) $($entry.DisplayVersion)" } else { 'not found yet' }
  Write-Host "poll: uninstall entry $entryText; setup exited=$($p.HasExited)"
  $ends = 0
  $settleUntil = (Get-Date).AddMinutes(4)
  while ((-not $p.HasExited) -and ((Get-Date) -lt $settleUntil)) {
    $child = @(Get-Process -Name 'AppsHub', 'MatboHub' -ErrorAction SilentlyContinue)
    if ($child.Count -gt 0) {
      $who = ($child | ForEach-Object { "$($_.ProcessName)#$($_.Id)" }) -join ', '
      Write-Host "child holding the setup's last step: $who - ending it"
      $child | Stop-Process -Force -ErrorAction SilentlyContinue
      $ends += 1
    }
    Start-Sleep -Seconds 5
  }
  if ($p.HasExited) {
    Write-Host "setup exited $($p.ExitCode) after $ends child end(s)"
    if ($p.ExitCode -ne 0) { throw "installer $path exited $($p.ExitCode)" }
  } else {
    Write-Host 'setup still running after the child was ended and 4 minutes; ending it'
    Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
    Write-Host 'setup did not exit on its own'
  }
  # Whatever happened, Inno's own log says where it stopped.
  if (Test-Path $setupLog) {
    Write-Host "== setup log tail: $setupLog =="
    Get-Content $setupLog -Tail 40 | ForEach-Object { Write-Host $_ }
    Write-Host '== end of setup log tail =='
  } else {
    Write-Host "setup wrote no log at $setupLog"
  }
  # The runtime is installed on this runner before the new setup runs. The setup must see it as
  # healthy and fetch nothing: the same machine state as one that already has the runtime.
  if ($leaf -like 'MatboHub-Setup*') {
    $logText = if (Test-Path $setupLog) { Get-Content $setupLog -Raw } else { '' }
    Check ($logText -match 'Windows App Runtime check result 0 ') 'the new setup finds the installed Windows App Runtime healthy' 'its log has no healthy result'
    Check ($logText -match 'setup report: not sent, turned off for this run \(log copy made\)') 'the new setup copies its log for the report and sends nothing when turned off' 'its log has no such line'
    Check ($logText -notmatch 'WindowsAppRuntimeInstall-x64\.exe') 'the new setup does not run the runtime installer when it is already there' 'the runtime installer ran'
  }
  Start-Sleep -Seconds 5
}

Write-Host '== stage: download the published 0.1.31 setup =='
$old = Join-Path $env:RUNNER_TEMP 'AppsHub-Setup-0.1.31.exe'
Invoke-WebRequest -Uri $OldSetupUrl -OutFile $old -UseBasicParsing
Write-Host '== stage: silent-install 0.1.31 =='
InstallSilently $old $OldDisplayNameLike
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
InstallSilently (Resolve-Path $NewSetup).Path $NewDisplayNameLike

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
# The new build moves the old data folder to the new name on its first start and then removes
# the old one (Legacy.MigrateData), so surviving means the file is at either path. The content
# is compared too, so a file that merely exists is not enough.
$movedSentinel = Join-Path (Join-Path $env:LOCALAPPDATA 'MatboHub') 'upgrade-check-sentinel.txt'
$where = if (Test-Path $movedSentinel) { $movedSentinel } elseif (Test-Path $sentinel) { $sentinel } else { '' }
$content = if ($where) { (Get-Content $where -Raw).Trim() } else { '' }
Check ($where -and $content -eq 'kept across the upgrade') 'user data folder and its contents survived' "file=$where content='$content'" 

if ($fail.Count -gt 0) {
  Write-Host "`n$($fail.Count) check(s) failed:"
  $fail | ForEach-Object { Write-Host " - $_" }
  exit 1
}
Write-Host "`nall upgrade checks passed"
