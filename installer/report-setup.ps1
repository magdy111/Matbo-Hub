# Sends the setup log as a report of kind "setup" to the same private logs endpoint the Hub
# uses. Run by MatboHub-Setup when it ends. It must never get in the way: every failure here is
# swallowed, the network call has a short time limit, and it exits 0 whatever happens.
# It sends text only (a cleaned, trimmed log). No installer, runtime or app package.
param(
  [string]$LogPath = '',
  [string]$Version = '',
  [string]$Outcome = '',
  [string]$Windows = '',
  [string]$Endpoint = '',
  [string]$Key = '',
  [string]$DryRunFile = ''
)

$ErrorActionPreference = 'SilentlyContinue'

function Clean([string]$text) {
  if ([string]::IsNullOrEmpty($text)) { return '' }
  # Same idea as the app's cleaner: account name, machine name, profile folder, e-mail
  # addresses, DOMAIN\account and access tokens never leave the machine.
  $profileDir = [Environment]::GetFolderPath('UserProfile')
  if ($profileDir -and $profileDir.Length -gt 3) { $text = $text.Replace($profileDir, '%USERPROFILE%') }
  $machine = $env:COMPUTERNAME
  if ($machine -and $machine.Length -gt 2) { $text = [regex]::Replace($text, [regex]::Escape($machine), '<pc>', 'IgnoreCase') }
  $domain = $env:USERDOMAIN
  if ($domain -and $domain.Length -gt 2) { $text = [regex]::Replace($text, [regex]::Escape($domain), '<pc>', 'IgnoreCase') }
  $user = $env:USERNAME
  if ($user -and $user.Length -gt 1) { $text = [regex]::Replace($text, '(?<!\w)' + [regex]::Escape($user) + '(?!\w)', '<user>', 'IgnoreCase') }
  $text = [regex]::Replace($text, 'gh[pousr]_[A-Za-z0-9]{20,}', '[redacted]')
  $text = [regex]::Replace($text, 'github_pat_[A-Za-z0-9_]{20,}', '[redacted]')
  $text = [regex]::Replace($text, '(?:<pc>|(?<![\w\\])(?!HK(?:CU|LM|CR|U|CC)\\)[A-Z][A-Z0-9-]{2,14})\\(?:<user>|[^\s\\"''<>|:*?/\])]{1,64})', '<account>')
  $text = [regex]::Replace($text, '[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+', '<email>')
  return $text
}

function Cut([string]$text, [int]$max) {
  if ($text.Length -le $max) { return $text }
  return $text.Substring(0, $max)
}

try {
  $log = ''
  if ($LogPath -and (Test-Path -LiteralPath $LogPath)) {
    $log = [System.IO.File]::ReadAllText($LogPath)
  }
  # Keep the end of the log: that is where a failure shows. Well under the server's limit.
  if ($log.Length -gt 120000) { $log = '[log cut: only the last 120000 characters are sent]' + "`n" + $log.Substring($log.Length - 120000) }

  $summary = Clean ("Setup $Version $Outcome`nWindows: $Windows`nPowerShell: $($PSVersionTable.PSVersion)")
  $payload = [ordered]@{
    app        = 'matbo-hub'
    appVersion = Cut (Clean $Version) 60
    hubVersion = Cut (Clean $Version) 60
    os         = Cut (Clean $Windows) 190
    kind       = 'setup'
    summary    = Cut $summary 7900
    log        = Clean $log
  }
  $json = $payload | ConvertTo-Json -Compress
  $bytes = [System.Text.Encoding]::UTF8.GetBytes($json)

  if ($DryRunFile) {
    [System.IO.File]::WriteAllBytes($DryRunFile, $bytes)
    exit 0
  }
  if (-not $Endpoint -or -not $Key) { exit 0 }

  [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
  Invoke-RestMethod -Method Post -Uri $Endpoint -Body $bytes -ContentType 'application/json; charset=utf-8' `
    -Headers @{ 'x-report-key' = $Key; 'user-agent' = 'MatboHub-Setup' } -TimeoutSec 15 | Out-Null
} catch {
  # Nothing here may fail the install.
}
exit 0
