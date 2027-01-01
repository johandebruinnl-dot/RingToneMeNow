#define AppName "RingToneMeNow"
#define AppVersion "0.1.0"

[Setup]
AppId={{43C5D2E7-0597-4B5A-8245-D0C31B75EC92}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=RingToneMeNow
DefaultDirName={localappdata}\Programs\RingToneMeNow
DefaultGroupName=RingToneMeNow
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\Builds\Installer
OutputBaseFilename=RingToneMeNowSetup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\RingToneMeNow.exe
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "..\Builds\Windows\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,*.log,*_BackUpThisFolder_ButDontShipIt\*,BurstDebugInformation_DoNotShip\*"

[Icons]
Name: "{userprograms}\RingToneMeNow"; Filename: "{app}\RingToneMeNow.exe"
Name: "{userdesktop}\RingToneMeNow"; Filename: "{app}\RingToneMeNow.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\RingToneMeNow.exe"; Description: "Launch RingToneMeNow"; Flags: nowait postinstall skipifsilent
