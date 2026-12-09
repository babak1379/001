#define AppName "Desktop CPU RAM Monitor"
#define AppVersion "1.0.1"
#define AppPublisher "Abbas"
#define AppExeName "DesktopCpuRamMonitor.exe"

[Setup]
AppId={{A8C6C4A2-9A2D-4F39-AE9A-1C3B7A0E9D21}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\DesktopCpuRamMonitor
DefaultGroupName={#AppName}
OutputDir=..\installer
OutputBaseFilename=DesktopCpuRamMonitor-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\{#AppExeName}

[Tasks]
Name: "autostart"; Description: "Run automatically when Windows starts"; Flags: unchecked

[Files]
Source: "publish\{#AppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: autostart

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "DesktopCpuRamMonitor"; ValueData: """{app}\{#AppExeName}"""; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent
