# Ultra+ Manager

A Windows desktop application for managing UltraPlus graphics enhancement mods for Unreal Engine games. Built with WinUI 3 and .NET 8.

## Contributing

Please let us know if you have any suggestions for improvements to the application or have any questions. If you would like to contribute you can find us in the Ultra Place discord.

### License
This project is licensed under the GNU General Public License v3.0 - see the [LICENSE](LICENSE) file for details.

## Project Overview

UltraPlus Mod Manager is a specialized tool that installs and manages graphics enhancement modifications for modern Unreal Engine games. It provides a unified interface for applying visual improvements, ray tracing enhancements, and performance optimizations across 50+ supported games.

## Architecture

### Technology Stack
- **Framework**: .NET 8 with WinUI 3
- **UI**: XAML with MVVM pattern
- **Target Platform**: Windows 10/11 (x64)
- **Package Management**: Self-contained deployment

### Core Components

#### Models (`src/Models/`)
- `Game.cs` - Represents a game with installation status, paths, and UltraPlus mod state (includes GameConfig class)
- `ConfigSetting.cs` - Individual mod configuration parameters
- `GameAddon.cs` - Additional mod components (paks, addons)
- `ModVersion.cs` - Version tracking for mod updates
- `GameDataFile.cs` - Structure for game database JSON
- `InstallMetadata.cs` - Tracks installation history
- `UserPreferences.cs` - User settings and preferences
- `VersionInfo.cs` - Application version information
- `Keybind.cs` - Keybinding configuration
- `WindowBounds.cs` - Window position and size persistence

#### Services (`src/Services/`)
- `GameDetectionService.cs` - Automatically discovers installed games from Steam, Epic, GamePass, GOG
- `EmbeddedModService.cs` - Handles mod installation/uninstallation with embedded mod files
- `ModService.cs` - Core mod management operations
- `S3ModService.cs` - Downloads mod files from cloud storage
- `ConfigService.cs` - Manages mod configuration files and settings
- `ConfigCategoryService.cs` - Organizes configuration settings into categories
- `GamePathService.cs` - Resolves game installation paths and mod directories
- `PathService.cs` - General path resolution utilities
- `GameDataService.cs` - Loads and manages game database
- `GameStatusService.cs` - Tracks game status information
- `ModVersionService.cs` - Tracks and retrieves mod versions
- `UpdateService.cs` - Handles application and mod updates
- `ThemeService.cs` - Manages UI theme preferences
- `PresetSharingService.cs` - Handles configuration preset import/export
- `ScreenshotService.cs` - Captures configuration screenshots
- `ThumbnailSyncService.cs` - Syncs game thumbnails from cloud
- `DataPersistenceService.cs` - Handles data persistence operations
- `GuidanceService.cs` - Provides user guidance and tips

#### ViewModels (`src/ViewModels/`)
- `MainViewModel.cs` - Primary UI state management and game operations
- `ConfigViewModel.cs` - Mod configuration interface (deprecated/unused)
- `SimpleConfigViewModel.cs` - Simplified configuration view
- `SettingsViewModel.cs` - Application preferences

#### Converters (`src/Converters/`)
- XAML value converters for data binding (14 converters for visibility, brushes, rotation, etc.)

#### Data (`src/Data/`)
- `GameDatabase.cs` - Game database management
- `UltraPlusSettings_UI.json` - UI configuration settings schema

#### Styles (`src/Styles/`)
- XAML styling resources

### Game Configuration System

Each supported game has a configuration structure in `game_configs/games/[GameName]/`:

```
GameName/
├── game_config.json     # Game metadata and mod settings
├── dev_config.json      # Development paths (not distributed)
├── paks/               # Optional pre-built mod packages
│   └── [ModName]/
└── addons/             # Optional additional components
    └── [AddonName]/
```

#### Game Config Schema
```json
{
  "name": "GameName",
  "full_name": "Display Name",
  "version": "5.4.4",
  "ue_game_path": "UnrealEngineProjectName",
  "nexus_url": "https://nexusmods.com/...",
  "wiki_url": "https://gitlab.com/ultra-plus/...",
  "flags": {
    "gamepass": true,
    "no_pak": false,
    "no_ue4ss": false,
    "install_root_only": false,
    "extensions_v2": true
  },
  "custom_repak": null,
  "ue4ss_version": ""
}
```

Note: `exe_path` and `install_folder` are extracted from `dev_config.json` during build and stored in the generated `gamedata.json`.

#### Executables outside `Binaries/Win*` (`executable_directory`)

Most Unreal games load UE4SS from `[UEProject]/Binaries/Win64` (or `WinGDK`/`WinGRTS`). Games whose UE4SS-loading executable lives elsewhere set `"executable_directory"` in `game_config.json`, for example Phantom Blade Zero (`"ue_game_path": "ProjectPBZ"`):

```json
{
  "ue_game_path": "ProjectPBZ",
  "executable_directory": "platform/steam"
}
```

- The value is the directory of that executable **relative to the game's install root**, with forward slashes. It must not be absolute or contain `..`. Omit it (or leave it empty) for the standard layout, which behaves exactly as before. The build script (`scripts/build_game_data.py`) validates it and emits it into `gamedata.json` only when set.
- When set, it replaces every `Binaries/Win*` lookup for that game on Windows and Linux: install detection, the UE4SS folder (`<install root>/<executable_directory>/ue4ss`), `UltraPlusConfig.ini` and `keybinds.ini` (`.../ue4ss/Mods/UltraPlusExtensions/scripts/config/`), uninstall, addons that go beside the executable (`.asi`), and launch scripts. Set `exe_path` in `dev_config.json` to the executable inside it (`platform/steam/PBZ.exe`); `ue_game_path` still locates `Content/Paks`.
- U+ ZIP entries under `<executable_directory>/...` install to `<install root>/<executable_directory>/...` (case-insensitive, either slash style); `Content/Paks` entries keep the project mapping. Such a package contains no `Binaries/Win*` folders, e.g. `ProjectPBZ/Content/Paks/~mods/*`, `platform/steam/dwmapi.dll`, `platform/steam/ue4ss/...`.
- The install root is inferred from a selected executable by stripping `executable_directory` from its folder, so picking `<root>/platform/steam/PBZ.exe` (or the root folder) manually works.

#### Optional launch script (Windows)

Set `"launch_script": "EACbegone.bat"` in a game's `SupportedGames` entry in `gamedata.json` to launch that file instead of the normal Steam, Epic, or executable launch path. Also set it in the game's `game_config.json` to preserve it when regenerating game data.

- The value must be a `.bat` or `.cmd` filename, not a path or command line. Omit it or leave it empty for the existing launch behavior.
- The script must be beside the **resolved game executable**, typically under `Binaries/Win64` or `Binaries/WinGDK` (or the game's `executable_directory`), not beside a root launcher. Its working directory is that folder.
- Include it in the standard U+ ZIP at `[UEProject]/Binaries/Win64/EACbegone.bat` (or the package's other `Win*` folder). The Windows installer maps that folder to the actual executable directory and tracks the script for uninstallation. Root-only packages retain their layout, so place the script at the executable's relative location.
- The configured script is installed even when using user-managed UE4SS. Other scripts do not bypass that filter.
- A missing or invalid configured script produces a launch error; it does not fall back to another launcher. Selected DirectX launch arguments are passed to the script; the script must forward them to the game if needed.

### Mod Installation Process

1. **Game Detection**: Scans Steam/Epic/GamePass/GOG libraries for supported games
2. **Path Resolution**: Locates game installation and mod directories
3. **Mod Download**: Fetches latest mod files from Cloudfront storage (AWS)
4. **Installation**: 
   - Copies `.pak` files to `[Game]/[UEProject]/Content/Paks/~mods/`
   - Installs UE4SS (Unreal Engine Scripting System) if needed
   - Installs UltraPlus Extensions for UE4SS
   - Applies configuration files
5. **Configuration**: Generates `UltraPlusConfig.ini` with user settings from UI

### Configuration Categories

The mod system organizes settings into logical groups (defined in `UltraPlusSettings_UI.json`):

- **System & Display**: DLSS, Frame Generation, FOV, HDR
- **Lighting & Illumination**: Lumen, dynamic lighting, ambient occlusion
- **Reflections**: Screen-space and ray-traced reflections
- **Visual Effects**: Post-processing, bloom, motion blur
- **Ray Tracing**: RTGI, RTAO, RT shadows and reflections
- **Level of Detail**: Draw distances, LOD bias, foliage quality
- **Fog & Atmosphere**: Volumetric fog, cloud quality

### Supported Games

The application supports 50+ Unreal Engine (and Cyberpunk) games including:
- S.T.A.L.K.E.R. 2: Heart of Chornobyl
- Silent Hill 2 (2024)
- Black Myth: Wukong
- Hogwarts Legacy
- Lies of P
- Lords of the Fallen
- Cyberpunk 2077 (special support)
- Star Wars Jedi: Fallen Order & Survivor
- And many more...

Game support is defined in `gamedata.json` which is generated from individual game configs in `game_configs/games/`.

### Build System

#### Python Scripts (`scripts/`)
- `build_game_data.py` - Generates `gamedata.json` from individual game configs
- `generate_game_status.py` - Creates game status tracking file
- `generate_game_table.py` - Generates markdown table of supported games
- `upload_gamedata_s3.py` - Uploads game data to S3
- `upload_version_s3.py` - Uploads Windows (and optionally `--platform linux|all`) installers and version metadata to S3
- `upload_linux_version_s3.py` - Uploads versioned Linux `.tar.gz`, updates the stable Linux download link, and publishes `version_linux.json`
- `extract_thumbnails.py` - Processes game thumbnail images

#### Build Process
1. Update `Version.txt` (and `linux/Version.txt` for Linux, or pass `--sync-linux` to `update_version.py`)
2. Run `update_version.py` to sync version across project files
3. Run `build_game_data.py` to generate `gamedata.json`
4. Build .NET project with `dotnet build` or Visual Studio
5. Create installer with Inno Setup using `installer.iss`

#### Build Scripts
- `build.bat` - Windows release build with version update and installer creation
- `build_linux.bat` / `linux/build.sh` - Linux release build (`linux-x64` self-contained `.tar.gz`)

#### Linux Releases & Stable Link
- Publish a Linux release: `py scripts/upload_linux_version_s3.py` (or `py scripts/upload_version_s3.py --platform linux` / `--platform all`)
- Update only the stable link: `py scripts/upload_linux_version_s3.py --stable-only`
- Stable Linux download link: `https://d25cpafae92g0h.cloudfront.net/installers/UltraPlusManager-Linux.tar.gz`
- Linux auto-update feed: `https://d25cpafae92g0h.cloudfront.net/version_linux.json`

### File Structure Context

```
ultraplus-mod-manager-2/
├── src/                    # C# source code
│   ├── Models/            # Data models
│   ├── Services/          # Business logic
│   ├── ViewModels/        # UI state management
│   ├── Views/             # XAML UI definitions
│   ├── Converters/        # XAML value converters
│   ├── Data/              # Database and settings
│   └── Styles/            # UI styling resources
├── game_configs/          # Per-game configuration
│   └── games/            # Individual game configs
├── Assets/               # UI resources
│   ├── Icon/             # Application icons
│   └── Thumbnails/       # Game artwork
├── installer/            # Installation package data
├── scripts/              # Python build automation
└── aws/                  # AWS infrastructure code
```

### Key Dependencies
- Microsoft.WindowsAppSDK 1.8.* (WinUI 3 framework)
- System.Text.Json 9.0.8 (Configuration parsing)
- Microsoft.Win32.Registry 5.0.0 (Game detection)
- System.Management 8.0.0 (Hardware detection)
- CommunityToolkit.Labs.WinUI.Controls.MarkdownTextBlock (Changelog display)
