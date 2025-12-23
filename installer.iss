[Setup]
AppName=UltraPlus Manager
AppVersion=1.0.8
VersionInfoVersion=1.0.8.0
DefaultDirName={autopf}\UltraPlus Manager
DefaultGroupName=UltraPlus Manager
OutputDir=installer
OutputBaseFilename=UltraPlusManager-Setup
Compression=lzma2/fast
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=Assets\Icon\U_LOGO_3.ico
UninstallDisplayIcon={app}\UltraPlusManager.exe
PrivilegesRequired=admin
AllowUNCPath=no
RestartIfNeededByRun=no
CloseApplications=yes
RestartApplications=yes



[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"; Flags: unchecked

[Files]
Source: "bin\x64\Release\net8.0-windows10.0.19041.0\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\UltraPlus Manager"; Filename: "{app}\UltraPlusManager.exe"; IconFilename: "{app}\Assets\Icon\U_LOGO_3.ico"
Name: "{commondesktop}\UltraPlus Manager"; Filename: "{app}\UltraPlusManager.exe"; IconFilename: "{app}\Assets\Icon\U_LOGO_3.ico"; Tasks: desktopicon



[Run]
Filename: "{app}\UltraPlusManager.exe"; Description: "Launch UltraPlus Manager"; Flags: nowait postinstall skipifsilent