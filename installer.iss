[Setup]
AppName=UltraPlus Manager
AppVersion=1.9.7
VersionInfoVersion=1.9.7.0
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

; Publisher info helps AV trust the installer
AppPublisher=UltraPlus Manager
AppPublisherURL=https://gitlab.com/ultra-plus/ultraplus-manager
AppSupportURL=https://gitlab.com/ultra-plus/ultraplus-manager/-/issues
AppUpdatesURL=https://gitlab.com/ultra-plus/ultraplus-manager/-/releases

; Version info metadata
VersionInfoCompany=UltraPlus Manager
VersionInfoDescription=UltraPlus Manager Setup
VersionInfoCopyright=Copyright (C) 2024-2026
VersionInfoProductName=UltraPlus Manager
VersionInfoProductVersion=1.7.0.0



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
  FindRec: TFindRec;
  ItemPath: String;
  ThumbnailsPath: String;
  ProgramFilesPath: String;
begin
  if CurStep = ssInstall then
  begin
    if DirExists(ExpandConstant('{app}')) then
    begin
      if FindFirst(ExpandConstant('{app}\*'), FindRec) then
      begin
        try
          repeat
            if (FindRec.Name <> '.') and (FindRec.Name <> '..') and 
               (FindRec.Name <> 'Data') and (FindRec.Name <> 'desktop.ini') then
            begin
              ItemPath := ExpandConstant('{app}\' + FindRec.Name);
              if FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0 then
                DelTree(ItemPath, True, True, True)
              else
                DeleteFile(ItemPath);
            end;
          until not FindNext(FindRec);
        finally
          FindClose(FindRec);
        end;
      end;
    end;
    
    ProgramFilesPath := ExpandConstant('{autopf}');
    if Pos(ProgramFilesPath, ExpandConstant('{app}')) = 1 then
    begin
      ThumbnailsPath := ExpandConstant('{localappdata}\UltraPlusManager\Thumbnails');
      if DirExists(ThumbnailsPath) then
        DelTree(ThumbnailsPath, True, True, True);
    end;
  end;
end;

[Run]
Filename: "{app}\UltraPlusManager.exe"; Description: "Launch UltraPlus Manager"; Flags: nowait postinstall skipifsilent