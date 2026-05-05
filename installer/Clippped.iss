; Inno Setup script for Clippped
; ------------------------------------------------------------
; Build the installer:
;   1. Run from repo root:   dotnet build .\Clippped\Clippped.csproj -c Release
;   2. Run Inno Setup:       "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" .\installer\Clippped.iss
;   3. Output:               .\installer\Output\ClipppedSetup-1.0.0.exe
;
; Strategy: target .NET Framework 4.8, which is preinstalled on every
; supported Windows 10 (1903+) and Windows 11 box. No runtime download.
; The whole installer ends up around ~1 MB.
; ------------------------------------------------------------

#define MyAppName        "Clippped"
#define MyAppVersion     "1.0.0"
#define MyAppPublisher   "Clippped"
#define MyAppURL         "https://github.com/shzbk/Clippped"
#define MyAppExeName     "Clippped.exe"
#define MyBuildDir       "..\Clippped\bin\Release\net48"

[Setup]
; A GUID identifying THIS app for the Windows uninstaller registry. Generate
; once and never change between versions — that's how upgrades replace the
; previous install instead of stacking duplicates.
AppId={{6D8B7D2A-9B8F-4E1F-9A4D-1B5E6F7A8C9D}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputBaseFilename=ClipppedSetup-{#MyAppVersion}
OutputDir=Output
SetupIconFile=..\Clippped\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/ultra
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 1903 (build 18362) — first version where .NET Framework 4.8 is
; guaranteed preinstalled. (4.8 was also pushed via Windows Update to older
; builds but isn't strictly guaranteed there.)
MinVersion=10.0.18362
CloseApplications=force
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon";   Description: "Create a &desktop shortcut";                          GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "startmenuicon"; Description: "Create a &Start menu entry";                          GroupDescription: "Additional shortcuts:"
Name: "autostart";     Description: "Start &Clippped automatically when Windows starts";   GroupDescription: "Auto-launch:"

[Files]
Source: "{#MyBuildDir}\{#MyAppExeName}";        DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyBuildDir}\Clippped.exe.config";    DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyBuildDir}\app.ico";                DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE";                           DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md";                         DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}";           Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"; Tasks: startmenuicon
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}";        Tasks: startmenuicon
Name: "{userdesktop}\{#MyAppName}";     Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Registry]
; Auto-start on logon. Per-user (HKCU) — no admin required, matches the
; in-app "Run on Windows startup" toggle.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
    ValueType: string; ValueName: "Clippped"; ValueData: """{app}\{#MyAppExeName}"""; \
    Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; \
    Flags: nowait postinstall skipifsilent

[UninstallRun]
; Best-effort: stop the running tray app before uninstall removes its files.
Filename: "{cmd}"; Parameters: "/C taskkill /IM {#MyAppExeName} /F"; \
    Flags: runhidden; RunOnceId: "StopClippped"
