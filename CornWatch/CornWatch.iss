; ─────────────────────────────────────────────────────────────────────────
; CornWatch.iss — Corn Systems installer script (Inno Setup 7.x; 6.x also works)
;
; Lives in:  CornWatch\CornWatch\  (next to the .csproj)
;
; USAGE: run build-cornwatch.cmd in the repo root. It runs the tests, publishes the portable
; exe to publish\, signs it when a certificate is configured, compiles this script with
; /DPublishDir=publish, and collects everything in release\. By hand, from this folder:
;   1. dotnet publish -c Release
;      Output: bin\Release\net10.0-windows\win-x64\publish\CornWatch.exe
;      (publish the project, not the .sln — the solution also contains the test project)
;   2. ISCC.exe CornWatch.iss
;   3. Output: installer_output\CornWatch-Setup-<version>.exe
;
; SIGNING: build-cornwatch.cmd passes /DSIGN plus /Ssigntool=<signtool command> when a code-signing
; certificate is set up. Then Setup.exe and the uninstaller it writes are signed too.
; Without /DSIGN the script builds unsigned.
;
; The version is read from the published exe so it can't drift from the .csproj.
; ─────────────────────────────────────────────────────────────────────────

#define MyAppName      "CornWatch"
#define MyAppPublisher "Corn Systems"
#define MyAppURL       "https://github.com/Corn-Systems/CornWatch"
#define MyAppExeName   "CornWatch.exe"
; build-cornwatch.cmd overrides this with /DPublishDir=publish.
#ifndef PublishDir
  #define PublishDir   "bin\Release\net10.0-windows\win-x64\publish"
#endif
#define FullVersion    GetVersionNumbersString(PublishDir + "\" + MyAppExeName)
; Drop the fourth (always 0) part: 0.4.0.0 -> 0.4.0
#define MyAppVersion   Copy(FullVersion, 1, RPos(".", FullVersion) - 1)

[Setup]
; Fixed GUID — never change between releases; Windows uses it to detect upgrades/uninstall.
AppId={{A2D7F81C-3E96-4B0A-8C14-5F2A9D0E7B32}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}

; Per-machine, 64-bit only, Program Files\CornWatch
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppPublisher}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 1809+ minimum (WebView2 Evergreen baseline)
MinVersion=10.0.17763

OutputDir=installer_output
OutputBaseFilename=CornWatch-Setup-{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
#ifdef SIGN
SignTool=signtool
SignedUninstaller=yes
#endif
; Prompt to close a running instance before copying files
CloseApplications=yes
RestartApplications=no
; The app's single-instance mutex (SingleInstance.cs), so setup and uninstall both notice a
; running CornWatch, including one hidden in the tray.
AppMutex=Local\CornSystems.CornWatch.SingleInstance

#ifexist "..\LICENSE"
LicenseFile=..\LICENSE
#endif
#ifexist "assets\cornwatch.ico"
SetupIconFile=assets\cornwatch.ico
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
; Desktop shortcut on by default
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Files]
; Single self-contained exe — the dashboard and icon are embedded in it (0.4.0+), so nothing
; else from the publish folder is needed (and stale files left there by older publishes stay out).
Source: "{#PublishDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
#ifexist "..\LICENSE"
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
#endif
#ifexist "..\THIRD-PARTY-NOTICES.txt"
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
#endif
; Bundled only so [Code] can extract it to {tmp}; never copied to {app}.
#ifexist "MicrosoftEdgeWebView2Setup.exe"
Source: "MicrosoftEdgeWebView2Setup.exe"; Flags: dontcopy
#endif

[Icons]
Name: "{group}\{#MyAppName}";           Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}";     Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
; ── WebView2 Evergreen Bootstrapper ────────────────────────────────────────
; WebView2 ships with Windows 11 and most modern Win10 images, but older or
; debloated machines may not have it.  The bootstrapper is a tiny (~2 MB)
; self-extracting stub from Microsoft that detects and downloads the runtime
; only when needed.  It exits silently when the runtime is already present.
;
; To enable: download MicrosoftEdgeWebView2Setup.exe from
;   https://developer.microsoft.com/en-us/microsoft-edge/webview2/
; and drop it next to CornWatch.iss.  The #ifexist guard keeps the .iss
; compilable even when the bootstrapper is absent (e.g. CI builds).
#ifexist "MicrosoftEdgeWebView2Setup.exe"
Filename: "{tmp}\MicrosoftEdgeWebView2Setup.exe"; \
  StatusMsg: "Installing WebView2 Runtime (if needed)..."; \
  Parameters: "/silent /install"; \
  Flags: shellexec waituntilterminated skipifdoesntexist; \
  BeforeInstall: ExtractBootstrapper
#endif

; Launch CornWatch after install (skip in /SILENT or /VERYSILENT runs).
; No runasoriginaluser here — CornWatch doesn't use per-user aliases like winget.
Filename: "{app}\{#MyAppExeName}"; \
  Description: "Launch {#MyAppName}"; \
  Flags: nowait postinstall skipifsilent

[Code]
#ifexist "MicrosoftEdgeWebView2Setup.exe"
// Extract the bootstrapper to {tmp} so it can run elevated from there.
procedure ExtractBootstrapper();
begin
  ExtractTemporaryFile('MicrosoftEdgeWebView2Setup.exe');
end;
#endif

// "Launch at startup" is a per-user HKCU Run value written by the app (StartupManager.cs), so
// [Registry] can't own it. Remove it on uninstall, or Windows keeps trying to start the deleted
// exe at every sign-in. HKCU here is the account that approved the UAC prompt; when that is a
// different admin account, the signed-in user's entry can't be reached from here and stays.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#MyAppName}');
end;

[InstallDelete]
; Upgrading from 0.3.0 and earlier: these used to sit next to the exe and are now embedded in it.
Type: filesandordirs; Name: "{app}\UI"
Type: filesandordirs; Name: "{app}\assets"

[UninstallDelete]
; Leave %AppData%\CornSystems\CornWatch alone (settings, logs, history —
; survives reinstall / upgrade).  Only clean up stale files in the install dir.
Type: files; Name: "{app}\*.log"
