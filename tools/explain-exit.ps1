# Turns an MatboHub exit code into something readable.
param([Parameter(Mandatory = $true)][int]$Code)

$u = [uint32]([int64]$Code -band 0xFFFFFFFF)
Write-Host ("Hex: 0x{0:X8}" -f $u)

if ($Code -eq 0) {
    Write-Host "MatboHub closed normally. If you never saw its window or tray icon, that is the problem."
}
elseif ($Code -eq 1) {
    Write-Host "MatboHub reported a failure. The message box or startup-error.txt says why."
}
elseif ($Code -eq -1073741515) {
    Write-Host "A required DLL was not found. The Windows App SDK files are missing from the publish folder,"
    Write-Host "or the build produced files for a different architecture."
}
elseif ($Code -eq -1073741701) {
    Write-Host "The executable could not load. Wrong architecture or a damaged DLL. This build expects win-x64."
}
elseif ($Code -eq -1073741819) {
    Write-Host "Access violation: the app crashed inside native code."
}
elseif ($Code -eq -1073741571) {
    Write-Host "Stack overflow."
}
elseif ($Code -eq -532462766) {
    Write-Host "An unhandled .NET exception ended the app. startup-error.txt and hub.log have the details."
}
elseif ($Code -eq -1073740771) {
    Write-Host "Windows closed the app."
}
else {
    Write-Host "Unrecognised exit code. Send it to me as it is."
}
