; Runeforge Windows installer (Inno Setup).
;
; Builds from the already-published win-x64 output. The installer is per-user by default
; and does not require administrator rights.
;
; Compile with:
;   ISCC /DMyAppVersion=<version> /DMyAppSourceDir=<publish dir> /DMyAppOutputDir=<dist> Runeforge.iss

#ifndef MyAppVersion
  #error MyAppVersion is required; use scripts/publish-win.ps1 -Installer
#endif
#ifndef MyAppSourceDir
  #error MyAppSourceDir must identify the published win-x64 directory
#endif
#ifndef MyAppOutputDir
  #define MyAppOutputDir "..\..\dist"
#endif

#if !FileExists(MyAppSourceDir + "\Runeforge.exe")
  #error Publish output must contain Runeforge.exe
#endif

[Setup]
AppId={{A0F52D83-2896-4A3B-BA5E-33E4BE389A4E}
AppName=Runeforge
AppVersion={#MyAppVersion}
AppVerName=Runeforge {#MyAppVersion}
AppPublisher=Runeforge
DefaultDirName={localappdata}\Programs\Runeforge
DefaultGroupName=Runeforge
UsePreviousAppDir=yes
UsePreviousTasks=yes
DisableDirPage=auto
UninstallLogMode=append
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#MyAppOutputDir}
OutputBaseFilename=Runeforge-Setup-{#MyAppVersion}
SetupIconFile=..\..\assets\branding\frameforge-icon.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\Runeforge.exe
UninstallDisplayName=Runeforge
VersionInfoVersion={#MyAppVersion}.0
VersionInfoDescription=Runeforge {#MyAppVersion}
VersionInfoProductName=Runeforge
VersionInfoProductVersion={#MyAppVersion}.0
CloseApplications=yes
CloseApplicationsFilter=Runeforge.exe
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#MyAppSourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Runeforge"; Filename: "{app}\Runeforge.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Runeforge.exe"; Comment: "Runeforge {#MyAppVersion}"
Name: "{autodesktop}\Runeforge"; Filename: "{app}\Runeforge.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Runeforge.exe"; Comment: "Runeforge {#MyAppVersion}"; Tasks: desktopicon

[Run]
Filename: "{app}\Runeforge.exe"; Description: "{cm:LaunchProgram,Runeforge}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent
