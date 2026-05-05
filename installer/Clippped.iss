; Inno Setup script for Clippped
; ------------------------------------------------------------
; Build the installer:
;   1. Run from repo root:   dotnet publish .\Clippped\Clippped.csproj -p:PublishProfile=win-x64 -c Release
;   2. Run Inno Setup:       "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" .\installer\Clippped.iss
;   3. Output:               .\installer\Output\ClipppedSetup-1.0.0.exe
;
; Strategy: framework-dependent build + runtime bootstrapping. Setup is tiny
; (~1 MB). The first install on a fresh machine downloads the .NET 8 Desktop
; Runtime from Microsoft (~57 MB). On machines that already have it, no
; download happens.
; ------------------------------------------------------------

#define MyAppName        "Clippped"
#define MyAppVersion     "1.0.0"
#define MyAppPublisher   "Clippped"
#define MyAppURL         "https://github.com/agostian/clippped"
#define MyAppExeName     "Clippped.exe"
#define MyPublishDir     "..\Clippped\bin\Release\net8.0-windows\win-x64\publish"
#define DotNetUrl        "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe"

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
MinVersion=10.0.17763
CloseApplications=force
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon";   Description: "Create a &desktop shortcut";                          GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "startmenuicon"; Description: "Create a &Start menu entry";                          GroupDescription: "Additional shortcuts:"
Name: "autostart";     Description: "Start &Clippped automatically when Windows starts";   GroupDescription: "Auto-launch:"

[Files]
Source: "{#MyPublishDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
; Ship app.ico from source — single-file publish strips loose content files,
; but we want the icon next to the EXE for shortcut/IconFilename references.
Source: "..\Clippped\app.ico";             DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE";                      DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md";                    DestDir: "{app}"; Flags: ignoreversion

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
; Install the .NET 8 Desktop Runtime if it was downloaded (only happens when
; it wasn't already present — see [Code] section below).
Filename: "{tmp}\windowsdesktop-runtime.exe"; \
    Parameters: "/install /quiet /norestart"; \
    StatusMsg: "Installing Microsoft .NET 8 Desktop Runtime..."; \
    Check: WasDotNetDownloaded; Flags: waituntilterminated

Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; \
    Flags: nowait postinstall skipifsilent

[UninstallRun]
; Best-effort: stop the running tray app before uninstall removes its files.
Filename: "{cmd}"; Parameters: "/C taskkill /IM {#MyAppExeName} /F"; \
    Flags: runhidden; RunOnceId: "StopClippped"

; ------------------------------------------------------------
; .NET runtime bootstrap — Pascal Script
; ------------------------------------------------------------
[Code]
var
  DownloadPage: TDownloadWizardPage;
  DotNetWasDownloaded: Boolean;

{ Returns True if any 8.x build of the Microsoft.WindowsDesktop.App runtime
  is registered. Checks both x64 and AnyCPU registry views. }
function IsDotNet8DesktopInstalled: Boolean;
var
  Names: TArrayOfString;
  i: Integer;
  Subkey: String;
begin
  Result := False;
  Subkey := 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App';
  if RegGetValueNames(HKEY_LOCAL_MACHINE, Subkey, Names) then
  begin
    for i := 0 to GetArrayLength(Names) - 1 do
      if (Length(Names[i]) >= 2) and (Copy(Names[i], 1, 2) = '8.') then
      begin
        Result := True;
        Exit;
      end;
  end;

  { Belt-and-braces: if the registry path lives under WOW6432Node on this box. }
  Subkey := 'SOFTWARE\WOW6432Node\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App';
  if RegGetValueNames(HKEY_LOCAL_MACHINE, Subkey, Names) then
  begin
    for i := 0 to GetArrayLength(Names) - 1 do
      if (Length(Names[i]) >= 2) and (Copy(Names[i], 1, 2) = '8.') then
      begin
        Result := True;
        Exit;
      end;
  end;
end;

function WasDotNetDownloaded: Boolean;
begin
  Result := DotNetWasDownloaded;
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  Result := True;
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage(
    'Microsoft .NET 8 Desktop Runtime',
    'Clippped needs the .NET 8 Desktop Runtime. Setup will download it from Microsoft.',
    @OnDownloadProgress);
  DotNetWasDownloaded := False;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpReady) and (not IsDotNet8DesktopInstalled) then
  begin
    DownloadPage.Clear;
    DownloadPage.Add('{#DotNetUrl}', 'windowsdesktop-runtime.exe', '');
    DownloadPage.Show;
    try
      try
        DownloadPage.Download;
        DotNetWasDownloaded := True;
        Result := True;
      except
        if MsgBox(
            'Could not download the .NET 8 Desktop Runtime:' + #13#10 + #13#10 +
            GetExceptionMessage + #13#10 + #13#10 +
            'Continue anyway? Clippped will not start until the runtime is installed.',
            mbError, MB_YESNO) = IDYES then
          Result := True
        else
          Result := False;
      end;
    finally
      DownloadPage.Hide;
    end;
  end;
end;
