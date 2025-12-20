[Setup]
AppName=UltraPlus Mod Manager 2
AppVersion=0.1.1
VersionInfoVersion=0.1.1.0
DefaultDirName={autopf}\UltraPlus Mod Manager 2
DefaultGroupName=UltraPlus Mod Manager 2
OutputDir=installer
OutputBaseFilename=UltraPlusModManager2-Setup
Compression=lzma2/ultra64
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=Assets\Icon\UMM_Dark.ico
UninstallDisplayIcon={app}\UltraPlusModManager.exe
PrivilegesRequired=admin
AllowUNCPath=no
RestartIfNeededByRun=no
CloseApplications=yes
RestartApplications=yes



[Files]
Source: "bin\x64\Release\net8.0-windows10.0.19041.0\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\UltraPlus Mod Manager 2"; Filename: "{app}\UltraPlusModManager.exe"; IconFilename: "{app}\Assets\Icon\UMM_Dark.ico"
Name: "{commondesktop}\UltraPlus Mod Manager 2"; Filename: "{app}\UltraPlusModManager.exe"; IconFilename: "{app}\Assets\Icon\UMM_Dark.ico"



[Run]
Filename: "{app}\UltraPlusModManager.exe"; Description: "Launch UltraPlus Mod Manager"; Flags: nowait postinstall skipifsilent