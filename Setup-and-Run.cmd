@echo off
setlocal EnableExtensions
title AppsHub - setup and run

set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "PROJ=%ROOT%\src\AppsHub\AppsHub.csproj"
set "OUT=%ROOT%\publish"
set "LOG=%ROOT%\setup-log.txt"

type nul >>"%LOG%" 2>nul
if not exist "%LOG%" set "LOG=%TEMP%\appshub-setup-log.txt"

rem Keep one previous run for reference and start this run with a clean log,
rem so the errors printed at the end belong to this run only.
if exist "%LOG%" move /y "%LOG%" "%LOG%.previous" >nul 2>&1
type nul >>"%LOG%" 2>nul

>>"%LOG%" echo.
>>"%LOG%" echo ==================== %DATE% %TIME% ====================
>>"%LOG%" echo Folder: %ROOT%

echo.
call :say "AppsHub - setup and run"
call :say "========================"
call :say ""

if not exist "%PROJ%" (
  call :say "ERROR: AppsHub.csproj was not found next to this file."
  call :say "Extract the whole zip first, then double-click this file inside the folder."
  goto :end_fail
)

call :say "[1/3] Looking for the .NET 10 SDK..."
call :resolve
if defined DOTNET goto :build

call :install
call :resolve
if not defined DOTNET goto :fail_install

:build
call :say "      Using %DOTNET%"
call :say ""
call :say "[2/3] Building. The first build downloads packages, so give it a few minutes..."
"%DOTNET%" publish "%PROJ%" -c Release -o "%OUT%" >>"%LOG%" 2>&1
if errorlevel 1 goto :fail_build
if not exist "%OUT%\AppsHub.exe" goto :fail_build
call :say "      Build finished."
call :say ""
call :say "[3/3] Starting AppsHub in this window."
call :say "      This window stays busy until AppsHub closes."
call :say "      If nothing appears after a minute, close this window and send me the log."
call :say ""

set "DLLCOUNT=0"
for /f %%c in ('dir /b "%OUT%\*.dll" 2^>nul ^| find /c /v ""') do set "DLLCOUNT=%%c"
call :say "      Publish folder: %DLLCOUNT% dll files."

rem Known Windows App SDK bug: dotnet publish forgets the app PRI for unpackaged apps,
rem and without it the app dies at startup. Copy it over from the build output.
if not exist "%OUT%\resources.pri" (
  for /f "delims=" %%f in ('dir /s /b "%ROOT%\src\AppsHub\bin\resources.pri" 2^>nul') do copy /y "%%f" "%OUT%\resources.pri" >nul 2>&1
)
if not exist "%OUT%\resources.pri" (
  for /f "delims=" %%f in ('dir /s /b "%ROOT%\src\AppsHub\bin\AppsHub.pri" 2^>nul') do copy /y "%%f" "%OUT%\resources.pri" >nul 2>&1
)
if exist "%OUT%\resources.pri" (
  call :say "      resources.pri: present."
) else (
  call :say "      resources.pri: MISSING. XAML will probably fail to load."
)
call :say ""

rem This is a framework-dependent build: WinUI needs the Windows App SDK runtime,
rem which is installed on the machine and is not carried in the publish folder.
powershell -NoProfile -ExecutionPolicy Bypass -Command "if (-not (Get-AppxPackage -Name 'Microsoft.WindowsAppRuntime.2.7*')) { exit 1 }" >nul 2>&1
if not errorlevel 1 goto :runtime_ok
call :say ""
call :say "This build needs the Windows App Runtime 2.7, and it is not installed here."
call :say "It is a one-time download of about 120 MB. Run it once, it asks for admin:"
call :say "  https://aka.ms/windowsappsdk/2.7/2.7.0/windowsappruntimeinstall-x64.exe"
call :say "Then double-click this file again."
goto :end_fail
:runtime_ok
call :say "      Windows App Runtime 2.7: present."
call :say ""

"%OUT%\AppsHub.exe"
set "APPCODE=%ERRORLEVEL%"

call :say ""
call :say "AppsHub exited with code %APPCODE%."
powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%\tools\explain-exit.ps1" -Code %APPCODE%
call :say ""
if not "%APPCODE%"=="0" goto :fail_launch

call :say "If you did not see the AppsHub window and its icon near the clock,"
call :say "send me these two files:"
call :say "  %LOG%"
call :say "  %LOCALAPPDATA%\AppsHub\logs\hub.log"
goto :end_ok

:install
call :say "      Not found. Installing it now."
where winget >nul 2>&1
if errorlevel 1 goto :install_script
call :say "      Windows may ask for permission. Click Yes."
call :say "      This can take a few minutes..."
winget install --id Microsoft.DotNet.SDK.10 -e --source winget --accept-package-agreements --accept-source-agreements >>"%LOG%" 2>&1
call :resolve
if defined DOTNET exit /b 0
call :say "      winget did not finish it. Trying a per-user install with no admin rights..."
:install_script
call :say "      Downloading the .NET installer..."
powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%\tools\install-dotnet.ps1" >>"%LOG%" 2>&1
call :resolve
exit /b 0

:resolve
set "DOTNET="
call :try "dotnet"
if defined DOTNET exit /b 0
call :try "%ProgramFiles%\dotnet\dotnet.exe"
if defined DOTNET exit /b 0
call :try "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe"
exit /b 0

:try
set "CAND=%~1"
if /i "%CAND%"=="dotnet" (
  where dotnet >nul 2>&1
  if errorlevel 1 exit /b 0
) else (
  if not exist "%CAND%" exit /b 0
)
"%CAND%" --list-sdks 2>nul | findstr /b /c:"10." >nul
if errorlevel 1 exit /b 0
set "DOTNET=%CAND%"
exit /b 0

:say
echo(%~1
>>"%LOG%" echo(%~1
exit /b 0

:fail_install
call :say ""
call :say "ERROR: the .NET 10 SDK could not be installed automatically."
call :say "Install it by hand, then run this file again:"
call :say "    winget install --id Microsoft.DotNet.SDK.10 -e"
goto :end_fail

:fail_build
call :say ""
call :say "ERROR: the build failed. The first compiler errors are below."
findstr /i /c:"error CS" /c:"error WMC" /c:"error MSB" "%LOG%" > "%TEMP%\appshub-errors.txt" 2>nul
if exist "%TEMP%\appshub-errors.txt" type "%TEMP%\appshub-errors.txt"
call :say ""
call :say "Send me setup-log.txt and I will fix it."
goto :end_fail

:fail_launch
call :say "AppsHub closed with an error, so something went wrong."
call :say ""
if exist "%LOCALAPPDATA%\AppsHub\startup-error.txt" (
  call :say "AppsHub wrote this error report:"
  echo ------------------------------------------------------------
  type "%LOCALAPPDATA%\AppsHub\startup-error.txt"
  echo ------------------------------------------------------------
  call :say ""
)
if exist "%LOCALAPPDATA%\AppsHub\logs\hub.log" (
  call :say "Last lines of the app log:"
  echo ------------------------------------------------------------
  powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-Content -LiteralPath '%LOCALAPPDATA%\AppsHub\logs\hub.log' -Tail 25"
  echo ------------------------------------------------------------
) else (
  call :say "No app log exists, so AppsHub stopped before it could write anything."
)
call :say ""
call :say "Send me setup-log.txt, plus startup-error.txt and hub.log if they exist."
goto :end_fail

:end_fail
echo.
echo ------------------------------------------------------------
echo Log file: %LOG%
echo ------------------------------------------------------------
pause
exit /b 1

:end_ok
echo.
echo ------------------------------------------------------------
echo Done.
echo ------------------------------------------------------------
pause
exit /b 0
