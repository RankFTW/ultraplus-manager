[Setup]
AppName=UltraPlus Manager
AppVersion=1.2.7
VersionInfoVersion=1.2.7.0
DefaultDirName={autopf}\UltraPlus Manager
DefaultGroupName=UltraPlus Manager
OutputDir=installer
OutputBaseFilename=UltraPlusManager-Setup
Compression=lzma2/ultra64
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=Assets\Icon\U_LOGO_3.ico
UninstallDisplayIcon={app}\UltraPlusManager.exe
PrivilegesRequired=admin
AllowUNCPath=no
RestartIfNeededByRun=no
CloseApplications=yes
RestartApplications=yes
DisableDirPage=no



[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"; Flags: unchecked

[Files]
Source: "bin\x64\Release\net8.0-windows10.0.19041.0\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\UltraPlus Manager"; Filename: "{app}\UltraPlusManager.exe"; IconFilename: "{app}\Assets\Icon\U_LOGO_3.ico"
Name: "{commondesktop}\UltraPlus Manager"; Filename: "{app}\UltraPlusManager.exe"; IconFilename: "{app}\Assets\Icon\U_LOGO_3.ico"; Tasks: desktopicon



[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  ThumbnailsPath: String;
  ProgramFilesPath: String;
  TempDataPath: String;
  DesktopIniPath: String;
  TempDesktopIniPath: String;
begin
  if CurStep = ssInstall then
  begin
    ProgramFilesPath := ExpandConstant('{autopf}');
    if (Pos(ProgramFilesPath, ExpandConstant('{app}')) <> 1) and DirExists(ExpandConstant('{app}\Data')) then
    begin
      TempDataPath := ExpandConstant('{tmp}\UltraPlusManager_Data');
      if DirExists(TempDataPath) then
        DelTree(TempDataPath, True, True, True);
      RenameFile(ExpandConstant('{app}\Data'), TempDataPath);
    end;
    
    DesktopIniPath := ExpandConstant('{app}\desktop.ini');
    if FileExists(DesktopIniPath) then
    begin
      TempDesktopIniPath := ExpandConstant('{tmp}\UltraPlusManager_desktop.ini');
      CopyFile(DesktopIniPath, TempDesktopIniPath, False);
    end;
    
    if DirExists(ExpandConstant('{app}')) then
      DelTree(ExpandConstant('{app}'), True, True, True);
    
    if Pos(ProgramFilesPath, ExpandConstant('{app}')) = 1 then
    begin
      ThumbnailsPath := ExpandConstant('{localappdata}\UltraPlusManager\Thumbnails');
      if DirExists(ThumbnailsPath) then
        DelTree(ThumbnailsPath, True, True, True);
    end;
  end;
  
  if CurStep = ssPostInstall then
  begin
    ProgramFilesPath := ExpandConstant('{autopf}');
    TempDataPath := ExpandConstant('{tmp}\UltraPlusManager_Data');
    if (Pos(ProgramFilesPath, ExpandConstant('{app}')) <> 1) and DirExists(TempDataPath) then
      RenameFile(TempDataPath, ExpandConstant('{app}\Data'));
    
    TempDesktopIniPath := ExpandConstant('{tmp}\UltraPlusManager_desktop.ini');
    if FileExists(TempDesktopIniPath) then
      CopyFile(TempDesktopIniPath, ExpandConstant('{app}\desktop.ini'), False);
  end;
end;

[Run]
Filename: "{app}\UltraPlusManager.exe"; Description: "Launch UltraPlus Manager"; Flags: nowait postinstall skipifsilent