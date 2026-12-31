[Setup]
AppName=UltraPlus Manager
AppVersion=2.1.2
VersionInfoVersion=2.1.2.0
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
VersionInfoProductVersion=2.1.2.0



[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"; Flags: unchecked

[InstallDelete]
; Clean only known UltraPlus Manager application files and removed dependencies on upgrade
; without risking unrelated user files if the user installs into a shared folder.
Type: files; Name: "{app}\UltraPlusManager.*"
Type: files; Name: "{app}\UltraPlusModManager.*"
Type: files; Name: "{app}\onnxruntime*.dll"
Type: files; Name: "{app}\DirectML.dll"
Type: files; Name: "{app}\Microsoft.ML.OnnxRuntime.dll"
Type: files; Name: "{app}\Microsoft.Windows.AI.*"
Type: files; Name: "{app}\Microsoft.Windows.Workloads.*"
Type: files; Name: "{app}\Microsoft.Windows.Widgets.*"
Type: files; Name: "{app}\Microsoft.Windows.Vision*.winmd"
Type: files; Name: "{app}\Microsoft.Windows.Internal.Vision.winmd"
Type: files; Name: "{app}\Microsoft.Windows.Private*.winmd"
Type: files; Name: "{app}\Microsoft.Windows.SemanticSearch.winmd"
Type: files; Name: "{app}\Microsoft.Graphics.Imaging*"
Type: files; Name: "{app}\Microsoft.Graphics.Internal.Imaging.winmd"
Type: files; Name: "{app}\Microsoft.Security.Authentication.OAuth.Projection.dll"
Type: files; Name: "{app}\WindowsAppRuntime.DeploymentExtensions.*"
Type: files; Name: "{app}\WindowsAppSdk.AppxDeploymentExtensions.*"
Type: files; Name: "{app}\WindowsAppRuntime.png"
Type: files; Name: "{app}\System.Numerics.Tensors.dll"
Type: files; Name: "{app}\workloads*.json"
Type: filesandordirs; Name: "{app}\NpuDetect"
Type: files; Name: "{app}\CommunityToolkit*.dll"
Type: files; Name: "{app}\Markdig.dll"
Type: files; Name: "{app}\HtmlAgilityPack.dll"
Type: files; Name: "{app}\RomanNumerals.dll"
Type: files; Name: "{app}\System.Management.dll"
Type: files; Name: "{app}\System.CodeDom.dll"
Type: files; Name: "{app}\Microsoft.DiaSymReader.Native.amd64.dll"
Type: files; Name: "{app}\mscordaccore*.dll"
Type: files; Name: "{app}\mscordbi.dll"
Type: files; Name: "{app}\createdump.exe"
Type: files; Name: "{app}\Microsoft.UI.Xaml.Phone.*"
Type: files; Name: "{app}\Microsoft.Web.WebView2.*"
Type: files; Name: "{app}\WebView2Loader.dll"
Type: filesandordirs; Name: "{app}\Assets\Thumbnails"

[Files]
Source: "bin\x64\Release\net8.0-windows10.0.19041.0\win-x64\publish\*"; DestDir: "{app}"; Excludes: "Data,Data\*"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\UltraPlus Manager"; Filename: "{app}\UltraPlusManager.exe"; IconFilename: "{app}\Assets\Icon\U_LOGO_3.ico"
Name: "{commondesktop}\UltraPlus Manager"; Filename: "{app}\UltraPlusManager.exe"; IconFilename: "{app}\Assets\Icon\U_LOGO_3.ico"; Tasks: desktopicon



[Code]
procedure RemoveStaleWinUiLocaleFolders(const AppDir: String);
var
  FindRec: TFindRec;
  SubDir: String;
  LowerName: String;
begin
  if not DirExists(AppDir) then
    Exit;

  if FindFirst(AddBackslash(AppDir) + '*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0) and
           (FindRec.Name <> '.') and (FindRec.Name <> '..') then
        begin
          LowerName := Lowercase(FindRec.Name);
          if LowerName <> 'en-us' then
          begin
            SubDir := AddBackslash(AppDir) + FindRec.Name;
            if FileExists(AddBackslash(SubDir) + 'Microsoft.ui.xaml.dll.mui') or
               FileExists(AddBackslash(SubDir) + 'Microsoft.UI.Xaml.Phone.dll.mui') then
            begin
              DeleteFile(AddBackslash(SubDir) + 'Microsoft.ui.xaml.dll.mui');
              DeleteFile(AddBackslash(SubDir) + 'Microsoft.UI.Xaml.Phone.dll.mui');
              RemoveDir(SubDir);
            end;
          end;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  AppDir: String;
  AppDataDir: String;
  ThumbnailsPath: String;
  DetectedCachePath: String;
  AppPathLower: String;
begin
  if CurStep = ssInstall then
  begin
    AppDir := ExpandConstant('{app}');
    RemoveStaleWinUiLocaleFolders(AppDir);

    AppPathLower := Lowercase(AppDir);
    if (Pos('\program files\', AppPathLower) > 0) or
       (Pos('\program files (x86)\', AppPathLower) > 0) then
    begin
      AppDataDir := ExpandConstant('{localappdata}\UltraPlusManager');
      ThumbnailsPath := AddBackslash(AppDataDir) + 'Thumbnails';
      if DirExists(ThumbnailsPath) then
        DelTree(ThumbnailsPath, True, True, True);

      DetectedCachePath := AddBackslash(AppDataDir) + 'detected_games_cache.json';
      if FileExists(DetectedCachePath) then
        DeleteFile(DetectedCachePath);
    end;
  end;
end;

[Run]
Filename: "{app}\UltraPlusManager.exe"; Description: "Launch UltraPlus Manager"; Flags: nowait postinstall skipifsilent