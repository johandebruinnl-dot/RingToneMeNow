#define AppName "RingToneMeNow Preview"
[Setup]
AppId={{5B1EF41F-EE67-47E0-9C93-2BFC382F85FA}
AppName={#AppName}
AppVersion=0.2.2
AppPublisher=RingToneMeNow
DefaultDirName={localappdata}\Programs\RingToneMeNowPreview
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\Builds\Installer
OutputBaseFilename=RingToneMeNowPreview022Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\RingToneMeNowPreview.exe
[Files]
Source: "..\Builds\Windows-v0.2.2-preview\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,*.log,*_BackUpThisFolder_ButDontShipIt\*,BurstDebugInformation_DoNotShip\*"
[Icons]
Name: "{userprograms}\RingToneMeNow Preview"; Filename: "{app}\RingToneMeNowPreview.exe"
[Run]
Filename: "{app}\RingToneMeNowPreview.exe"; Description: "Launch RingToneMeNow Preview"; Flags: nowait postinstall skipifsilent
