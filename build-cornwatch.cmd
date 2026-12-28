@echo off
setlocal EnableExtensions
rem -------------------------------------------------------------------------
rem build-cornwatch.cmd - builds the CornWatch release files into CornWatch\release\:
rem   release\CornWatch-Portable.exe
rem   release\CornWatch-Setup-<version>.exe
rem   release\SHA256SUMS.txt
rem   release\THIRD-PARTY-NOTICES.txt
rem Needs the .NET 10 SDK and Inno Setup 7 (Inno Setup 6 also works).
rem Double-click it, or run it from any folder. The version comes from <Version> in CornWatch.csproj.
rem
rem Unit tests run first and stop the build if any fail. Set SKIP_TESTS=1 to skip them.
rem
rem Code signing (optional). Set ONE of these before running:
rem   SIGN_CERT_SHA1       thumbprint of a code-signing certificate in your certificate store
rem                        (also works for a hardware token / cloud HSM that exposes one)
rem   SIGN_PFX             path to a .pfx file, with SIGN_PFX_PASSWORD
rem Optional: SIGN_TIMESTAMP (default http://timestamp.digicert.com)
rem With neither set, everything is built unsigned.
rem
rem Optional: drop MicrosoftEdgeWebView2Setup.exe next to CornWatch.iss and the installer
rem bundles the WebView2 bootstrapper (see CornWatch.iss).
rem -------------------------------------------------------------------------

cd /d "%~dp0CornWatch" || goto :fail

where dotnet >nul 2>&1 || (
    echo.
    echo The .NET SDK was not found - get .NET 10 from https://dotnet.microsoft.com/download/dotnet/10.0
    goto :fail
)

if not defined SIGN_TIMESTAMP set "SIGN_TIMESTAMP=http://timestamp.digicert.com"
set "SIGNING="
if defined SIGN_CERT_SHA1 set "SIGNING=1"
if defined SIGN_PFX set "SIGNING=1"

if defined SIGNING call :findSigntool || goto :fail

rem Find Inno Setup before spending time on tests and publishing.
set "ISCC="
for %%v in (7 6) do (
    if not defined ISCC if exist "%LOCALAPPDATA%\Programs\Inno Setup %%v\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup %%v\ISCC.exe"
    if not defined ISCC if exist "%ProgramFiles(x86)%\Inno Setup %%v\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup %%v\ISCC.exe"
    if not defined ISCC if exist "%ProgramFiles%\Inno Setup %%v\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup %%v\ISCC.exe"
)
if not defined ISCC (
    echo.
    echo Inno Setup 7 not found - get it from https://jrsoftware.org/isinfo.php
    goto :fail
)

echo.
if defined SKIP_TESTS (
    echo [1/5] Skipping unit tests ^(SKIP_TESTS is set^).
) else (
    echo [1/5] Running unit tests...
    dotnet test "..\CornWatch.sln" -c Release --nologo -v q || goto :fail
)

echo.
echo [2/5] Publishing the portable single-file exe...
if exist publish rmdir /s /q publish
dotnet publish CornWatch.csproj -c Release -o publish --nologo || goto :fail

if defined SIGNING (
    echo.
    echo [3/5] Signing CornWatch.exe...
    call :sign "publish\CornWatch.exe" || goto :fail
) else (
    echo.
    echo [3/5] Skipping code signing - no certificate configured.
)

echo.
echo [4/5] Compiling the installer...
if exist installer_output rmdir /s /q installer_output
if defined SIGNING (
    rem Inno signs Setup.exe and the uninstaller it embeds; $q is Inno's quote, $f the file to sign
    "%ISCC%" /Q /DPublishDir=publish /DSIGN "/Ssigntool=$q%SIGNTOOL%$q %ISS_SIGN_ARGS% $f" CornWatch.iss || goto :fail
) else (
    "%ISCC%" /Q /DPublishDir=publish CornWatch.iss || goto :fail
)

set "SETUP="
for %%f in ("installer_output\CornWatch-Setup-*.exe") do set "SETUP=%%~nxf"
if not defined SETUP (
    echo.
    echo Inno Setup finished but no CornWatch-Setup-*.exe was found in installer_output.
    goto :fail
)

echo.
echo [5/5] Collecting release files and checksums...
if exist release rmdir /s /q release
mkdir release || goto :fail
copy /y "publish\CornWatch.exe" "release\CornWatch-Portable.exe" >nul || goto :fail
copy /y "installer_output\%SETUP%" "release\%SETUP%" >nul || goto :fail
copy /y "..\THIRD-PARTY-NOTICES.txt" "release\" >nul || goto :fail
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "Get-ChildItem release -Filter *.exe | Sort-Object Name | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name } | Set-Content -Encoding ascii release\SHA256SUMS.txt" || goto :fail

if defined SIGNING (
    "%SIGNTOOL%" verify /pa /q "release\CornWatch-Portable.exe" || goto :fail
    "%SIGNTOOL%" verify /pa /q "release\%SETUP%" || goto :fail
    echo Signatures verified.
)

echo.
echo Done:
echo   %CD%\release\CornWatch-Portable.exe
echo   %CD%\release\%SETUP%
echo   %CD%\release\SHA256SUMS.txt
echo   %CD%\release\THIRD-PARTY-NOTICES.txt
start "" explorer.exe "%CD%\release"
echo.
pause
exit /b 0

rem -- helpers ---------------------------------------------------------------

:findSigntool
rem signtool ships with the Windows SDK; take the newest x64 copy, or one already on PATH
set "SIGNTOOL="
for /f "delims=" %%i in ('where signtool.exe 2^>nul') do if not defined SIGNTOOL set "SIGNTOOL=%%i"
if not defined SIGNTOOL for /f "delims=" %%i in ('dir /b /s /o:n "%ProgramFiles(x86)%\Windows Kits\10\bin\*signtool.exe" 2^>nul ^| findstr /i "\\x64\\"') do set "SIGNTOOL=%%i"
if not defined SIGNTOOL (
    echo.
    echo A signing certificate is configured but signtool.exe wasn't found.
    echo Install the Windows SDK ^(Signing Tools^) or add signtool.exe to PATH.
    exit /b 1
)
rem The same arguments twice: once for cmd ("), once for Inno's /S ($q)
if defined SIGN_CERT_SHA1 (
    set "SIGN_ARGS=sign /fd sha256 /tr "%SIGN_TIMESTAMP%" /td sha256 /sha1 %SIGN_CERT_SHA1%"
    set "ISS_SIGN_ARGS=sign /fd sha256 /tr $q%SIGN_TIMESTAMP%$q /td sha256 /sha1 %SIGN_CERT_SHA1%"
) else (
    set "SIGN_ARGS=sign /fd sha256 /tr "%SIGN_TIMESTAMP%" /td sha256 /f "%SIGN_PFX%" /p "%SIGN_PFX_PASSWORD%""
    set "ISS_SIGN_ARGS=sign /fd sha256 /tr $q%SIGN_TIMESTAMP%$q /td sha256 /f $q%SIGN_PFX%$q /p $q%SIGN_PFX_PASSWORD%$q"
)
echo Signing with: %SIGNTOOL%
exit /b 0

:sign
"%SIGNTOOL%" %SIGN_ARGS% %1 || exit /b 1
exit /b 0

:fail
echo.
echo Build failed - see the messages above.
pause
exit /b 1
