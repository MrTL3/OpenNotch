; SPDX-License-Identifier: MPL-2.0
; Open Notch — Per-User Windows 11 Installer (Zero UAC / Lowest Privileges)
; Build with Inno Setup 6: iscc /DAppVersion=1.0.0 installer\OpenNotch.iss

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

#ifndef PublishDir
  #define PublishDir "..\artifacts\publish-standalone\win-x64"
#endif

#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

[Setup]
AppId={{8D6B2A1E-5B74-4F92-9A0E-3C1E7A4E9B21}
AppName=Open Notch
AppVersion={#AppVersion}
AppVerName=Open Notch {#AppVersion}
AppPublisher=Open Notch Open Source Project
AppPublisherURL=https://github.com/MrTL3/OpenNotch
AppSupportURL=https://github.com/MrTL3/OpenNotch/issues
AppUpdatesURL=https://github.com/MrTL3/OpenNotch/releases
DefaultDirName={localappdata}\Programs\OpenNotch
DefaultGroupName=Open Notch
AllowNoIcons=yes
LicenseFile=..\LICENSE
OutputDir={#OutputDir}
OutputBaseFilename=OpenNotch-Setup-{#AppVersion}-win-x64
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
UninstallDisplayIcon={app}\OpenNotch.exe
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "autostart"; Description: "Start Open Notch automatically with Windows / Iniciar Open Notch con Windows"; GroupDescription: "Startup / Inicio:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE-SDK"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\NOTICE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Open Notch"; Filename: "{app}\OpenNotch.exe"
Name: "{autodesktop}\Open Notch"; Filename: "{app}\OpenNotch.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "OpenNotch"; ValueData: """{app}\OpenNotch.exe"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\OpenNotch.exe"; Description: "{cm:LaunchProgram,Open Notch}"; Flags: nowait postinstall skipifsilent
