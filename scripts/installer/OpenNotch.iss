; SPDX-License-Identifier: MPL-2.0
; =============================================================================
; Open Notch 1.0 — Inno Setup 6 Per-User Installer Script (asInvoker / No UAC)
; =============================================================================
; Requirements:
;   1. Run scripts\build-release.ps1 first to populate ..\..\artifacts\publish\win-x64\
;   2. Compile with Inno Setup 6: ISCC.exe scripts\installer\OpenNotch.iss
;
; Honesty notice:
;   Local installer builds are UNSIGNED. Public official releases are planned
;   for free OSI open-source code signing via SignPath Foundation.
; =============================================================================

#define MyAppName "Open Notch"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Open Notch Contributors"
#define MyAppURL "https://github.com/OpenNotch/OpenNotch"
#define MyAppExeName "OpenNotch.exe"
#define PublishDir "..\..\artifacts\publish\win-x64"
#define OutputDir "..\..\artifacts"

[Setup]
; Stable GUID for Open Notch 1.0 per-user installation
AppId={{8E9A3F42-5C71-4B28-9E14-7D3A61C82F10}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
LicenseFile=..\..\LICENSE
InfoBeforeFile=..\..\PRIVACY.md
; Strict least privilege: per-user install in %LocalAppData%\Programs\OpenNotch, NEVER requests UAC
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
DefaultDirName={localappdata}\Programs\OpenNotch
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 11 22H2 (Build 22621) minimum
MinVersion=10.0.22621
OutputDir={#OutputDir}
OutputBaseFilename=OpenNotch-{#MyAppVersion}-win-x64-setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
UninstallDisplayName={#MyAppName} {#MyAppVersion}
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription=Open Notch — Native Open-Source Dynamic Notch for Windows 11
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "autostart"; Description: "Iniciar Open Notch automáticamente al iniciar sesión en Windows (usuario actual)"; GroupDescription: "Inicio automático:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Optional per-user auto-start matching OpenNotch.Windows.AutoStartService (HKCU only)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "OpenNotch"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Clean up any temporary files inside the install directory while preserving %LocalAppData%\OpenNotch\ by default
Type: filesandordirs; Name: "{app}"

[Code]
// Clean uninstaller: preserve user configuration in %LocalAppData%\OpenNotch\ by default,
// and optionally let the user choose whether to delete local data interactively.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  UserDataDir: string;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Always remove HKCU Run entry even if user toggled autostart inside the app UI
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'OpenNotch');

    UserDataDir := ExpandConstant('{localappdata}\OpenNotch');
    if DirExists(UserDataDir) and not UninstallSilent then
    begin
      if MsgBox(
        '¿Deseas eliminar también tu configuración y datos locales de Open Notch en:' + #13#10 +
        UserDataDir + #13#10#13#10 +
        'Pulsa "No" para conservar tu configuración para futuras instalaciones (recomendado).',
        mbConfirmation,
        MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(UserDataDir, True, True, True);
      end;
    end;
  end;
end;
