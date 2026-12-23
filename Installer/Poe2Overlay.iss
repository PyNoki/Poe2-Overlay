#define AppName "Poe2 Overlay"
#define AppExe "Poe2Overlay.exe"
#define ProjectUrl "https://github.com/PyNoki/Poe2-Overlay"
#define FileVersion GetVersionNumbersString(AddBackslash(SourcePath) + "..\" + AppExe)

[Setup]
AppId=PyNoki.Poe2Overlay
AppName={#AppName}
; Display the three-part release version, omitting the fourth file version component.
AppVersion={#RemoveFileExt(FileVersion)}
VersionInfoVersion={#FileVersion}
AppPublisher=PyNoki
AppPublisherURL={#ProjectUrl}
AppSupportURL={#ProjectUrl}/issues
AppUpdatesURL={#ProjectUrl}/releases/latest
MinVersion=10.0
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Poe2Overlay
DisableDirPage=yes
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#AppExe}
; Match the application mutex, including older installations.
AppMutex=Local\PoE2ShopDesk
CloseApplications=no
WizardStyle=modern
SetupIconFile=..\.build\Poe2Overlay.ico
OutputDir=..\dist
OutputBaseFilename=Poe2Overlay-Setup

[Messages]
SetupAppRunningError=Right-click %1 in the Windows system tray and choose Exit before installing.%n%nClick OK to try again, or Cancel to quit Setup.
UninstallAppRunningError=Right-click %1 in the Windows system tray and choose Exit before uninstalling.%n%nClick OK to try again, or Cancel to stop.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\{#AppExe}"; DestDir: "{app}"
Source: "..\LICENSE"; DestDir: "{app}"

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
