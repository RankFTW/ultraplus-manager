# UltraPlus Mod Manager 2

A Windows desktop application for managing UltraPlus graphics enhancement mods for Unreal Engine games. Built with WinUI 3 and .NET 8.

## Project Overview

UltraPlus Mod Manager is a specialized tool that installs and manages graphics enhancement modifications for modern Unreal Engine games. It provides a unified interface for applying visual improvements, ray tracing enhancements, and performance optimizations across 60+ supported games.

## Architecture

### Technology Stack
- **Framework**: .NET 8 with WinUI 3
- **UI**: XAML with MVVM pattern
- **Target Platform**: Windows 10/11 (x64)
- **Package Management**: Self-contained deployment

### Core Components

#### Models (`src/Models/`)
- `Game.cs` - Represents a game with installation status, paths, and UltraPlus mod state
- `GameConfig.cs` - Configuration structure for game-specific settings
- `ConfigSetting.cs` - Individual mod configuration parameters
- `GameAddon.cs` - Additional mod components (paks, addons)
- `ModVersion.cs` - Version tracking for mod updates

#### Services (`src/Services/`)
- `GameDetectionService.cs` - Automatically discovers installed games
- `ModService.cs` - Handles mod installation/uninstallation via Python scripts
- `ConfigService.cs` - Manages mod configuration files and settings
- `GamePathService.cs` - Resolves game installation paths and mod directories
- `S3ModService.cs` - Downloads mod files from cloud storage
- `UpdateService.cs` - Handles application and mod updates

#### ViewModels (`src/ViewModels/`)
- `MainViewModel.cs` - Primary UI state management
- `ConfigViewModel.cs` - Mod configuration interface
- `SettingsViewModel.cs` - Application preferences

### Game Configuration System

Each supported game has a configuration structure in `game_configs/games/[GameName]/`:

```
GameName/
├── game_config.json     # Game metadata and paths
├── dev_config.json      # Development settings
├── paks/               # Pre-built mod packages
│   └── [ModName]/
└── addons/             # Additional components
    └── [AddonName]/
```

#### Game Config Schema
```json
{
  "name": "GameName",
  "full_name": "Display Name",
  "ue_game_path": "UnrealEngineProjectName",
  "nexus_url": "https://nexusmods.com/...",
  "flags": {
    "gamepass": false,
    "no_pak": false,
    "no_ue4ss": false
  },
  "exe_path": "relative/path/to/executable.exe",
  "install_folder": "Steam Install Folder Name"
}
```

### Mod Installation Process

1. **Game Detection**: Scans Steam/GamePass libraries for supported games
2. **Path Resolution**: Locates game installation and mod directories
3. **Mod Download**: Fetches latest mod files from S3 storage
4. **Installation**: 
   - Copies `.pak` files to `[Game]/[UEProject]/Content/Paks/~mods/`
   - Installs UE4SS (Unreal Engine 4 Scripting System) if needed
   - Applies configuration files
5. **Configuration**: Generates `UltraPlusConfig.ini` with user settings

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

The application supports 60+ modern Unreal Engine games including:
- S.T.A.L.K.E.R. 2: Heart of Chornobyl
- Silent Hill 2 (2024)
- Black Myth: Wukong
- Hogwarts Legacy
- Lies of P
- Lords of the Fallen
- And many more...

Game support is defined in `gamedata.json` with search terms and metadata.

### Build System

#### Python Scripts
- `build_game_data.py` - Generates game database from configs
- `update_version.py` - Updates version numbers across files
- `extract_thumbnails.py` - Processes game thumbnail images

#### Build Process
1. Version update via Python script
2. Game data generation from individual configs
3. .NET compilation with embedded resources
4. Inno Setup installer creation

### File Structure Context

```
ultraplus-mod-manager-2/
├── src/                    # C# source code
│   ├── Models/            # Data models
│   ├── Services/          # Business logic
│   ├── ViewModels/        # UI state management
│   └── Views/             # XAML UI definitions
├── game_configs/          # Per-game configuration
│   └── games/            # Individual game configs
├── Assets/               # UI resources
│   ├── Icon/             # Application icons
│   └── Thumbnails/       # Game artwork
├── installer/            # Installation package data
└── [Build Scripts]       # Python automation
```

### Key Dependencies
- Microsoft.WindowsAppSDK (WinUI 3)
- System.Text.Json (Configuration parsing)
- Microsoft.Win32.Registry (Game detection)

This architecture enables automated game detection, centralized mod management, and a consistent user experience across diverse Unreal Engine titles.