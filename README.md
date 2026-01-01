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
- `upload_version_s3.py` - Uploads version info to S3
- `extract_thumbnails.py` - Processes game thumbnail images

#### Build Process
1. Update `Version.txt` manually
2. Run `update_version.py` to sync version across project files
3. Run `build_game_data.py` to generate `gamedata.json`
4. Build .NET project with `dotnet build` or Visual Studio
5. Create installer with Inno Setup using `installer.iss`

#### Build Scripts
- `build.bat` - Release build with version update and installer creation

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
