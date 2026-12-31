#!/usr/bin/env python3
import os
import re
import json
import shutil
from pathlib import Path
from game_whitelist import GAME_WHITELIST

def get_steam_roots():
    """Return candidate Steam root directories, including the Windows registry entry."""
    candidates = []
    try:
        import winreg
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam") as key:
            steam_path, _ = winreg.QueryValueEx(key, "SteamPath")
            if steam_path:
                candidates.append(steam_path)
    except (ImportError, OSError):
        pass

    candidates.extend([
        r"C:\Program Files (x86)\Steam",
        r"E:\Steam",
        r"D:\Steam"
    ])

    roots = []
    seen = set()
    for path in candidates:
        norm = os.path.normpath(path)
        key = os.path.normcase(norm)
        if key not in seen:
            seen.add(key)
            roots.append(norm)
    return roots

def get_steam_library_paths(steam_path):
    """Return Steam library folders associated with steam_path via libraryfolders.vdf."""
    libraries = []
    seen = set()

    def add_library(path):
        norm = os.path.normpath(path)
        key = os.path.normcase(norm)
        if key not in seen:
            seen.add(key)
            libraries.append(norm)

    add_library(steam_path)

    vdf_path = os.path.join(steam_path, "steamapps", "libraryfolders.vdf")
    if os.path.exists(vdf_path):
        try:
            with open(vdf_path, 'r', encoding='utf-8', errors='ignore') as f:
                vdf_content = f.read()
            for match in re.finditer(r'"path"\s*"([^"]+)"', vdf_content, re.IGNORECASE):
                lib_path = match.group(1).replace('\\\\', '\\')
                add_library(lib_path)
        except OSError:
            pass

    return libraries

def extract_steam_thumbnails():
    """Extract Steam thumbnails and copy to assets folder"""
    games_dir = "game_configs/games"
    assets_dir = "Assets/Thumbnails"
    
    # Create assets directory
    os.makedirs(assets_dir, exist_ok=True)
    
    # Steam root paths to check (primary install holds appcache/librarycache)
    steam_paths = get_steam_roots()
    
    for game_folder in os.listdir(games_dir):
        game_path = os.path.join(games_dir, game_folder)
        if (not os.path.isdir(game_path) or 
            game_folder.startswith('.') or
            (GAME_WHITELIST is not None and game_folder not in GAME_WHITELIST)):
            continue
            
        # Load game config to get search terms
        game_config_path = os.path.join(game_path, "game_config.json")
        if not os.path.exists(game_config_path):
            continue
            
        with open(game_config_path, 'r') as f:
            config = json.load(f)
        
        game_name = config.get("game_name") or config.get("name", game_folder)
        
        # Search for Steam thumbnail
        for steam_path in steam_paths:
            if not os.path.exists(steam_path):
                continue
                
            cache_dir = os.path.join(steam_path, "appcache", "librarycache")
            if not os.path.exists(cache_dir):
                continue

            # Collect manifests from the root and all secondary library folders directly
            # (do not trust libraryfolders.vdf's "apps" map, which may lag behind installs)
            manifests = []
            for lib_path in get_steam_library_paths(steam_path):
                steamapps_dir = os.path.join(lib_path, "steamapps")
                if not os.path.exists(steamapps_dir):
                    continue
                for manifest_file in os.listdir(steamapps_dir):
                    if manifest_file.startswith("appmanifest_") and manifest_file.endswith(".acf"):
                        manifests.append((os.path.join(steamapps_dir, manifest_file), manifest_file))
                
            # Find appid by matching game folder in manifest files
            appid = None
            
            for manifest_path, manifest_file in manifests:
                try:
                    with open(manifest_path, 'r', encoding='utf-8', errors='ignore') as f:
                        content = f.read()
                        # Check if this manifest contains our game folder or game name
                        content_lower = content.lower()
                        game_name_lower = game_name.lower()
                        
                        # Filter special characters for better matching
                        game_name_filtered = re.sub(r'[^a-z0-9]', '', game_name_lower)
                        content_filtered = re.sub(r'[^a-z0-9]', '', content_lower)
                                                
                        # Special matching for specific games
                        match_found = False
                        if game_folder in ["Robocop", "RobocopUnfinishedBusiness"]:
                            match_found = any(term in content_lower for term in ["robocop", "rogue", "city"])
                        elif game_folder == "SilentHill2":
                            match_found = any(term in content_lower for term in ["silent", "hill", "sh2"])
                        elif game_folder == "Wukong":
                            match_found = any(term in content_lower for term in ["black", "myth", "wukong"])
                        elif game_folder == "Stalker2":
                            match_found = any(term in content_lower for term in ["stalker", "s.t.a.l.k.e.r", "chornobyl"])
                        elif game_folder == "Expedition33":
                            match_found = any(term in content_lower for term in ["clair", "obscur", "expedition"])
                        elif game_folder == "TitanQuest2":
                            match_found = any(term in content_lower for term in ["titan", "quest"])
                        elif game_folder == "MetalGearSolidDelta":
                            match_found = any(term in content_lower for term in ["MGS", "metalgear", "solid"])
                        elif game_folder == "SilentHillF":
                            match_found = any(term in content_lower for term in ["silent hill f", "silenthill f", "silent hill: f"])
                        elif game_folder == "AlienRogueIncursion":
                            match_found = any(term in content_lower for term in ["alien rogue", "alienrogueincursionee"])
                        elif game_folder == "LittleNightmares3":
                            match_found = any(term in content_lower for term in ["little nightmares", "Little Nightmares III"])
                        elif game_folder == "SquirrelWithAGun":
                            match_found = any(term in content_lower for term in ["squirrel", "Squirrel with a gun"])
                        elif game_folder == "SpeciesUnknown":
                            match_found = any(term in content_lower for term in ["species", "species: unknown"])
                        elif game_folder == "CodeVein2":
                            match_found = any(term in content_lower for term in ["codevein2", "code vein 2"])
                        elif game_folder == "DeepRockRogueCore":
                            match_found = any(term in content_lower for term in ["deeprockgalacticroguecore", "roguecore", "rogue core"])
                        else:
                            # Convert roman numerals to decimal
                            def roman_to_decimal(text):
                                roman_map = {'ii': '2', 'iii': '3', 'iv': '4', 'v': '5', 'vi': '6', 'vii': '7', 'viii': '8', 'ix': '9', 'x': '10'}
                                for roman, decimal in roman_map.items():
                                    text = re.sub(r'\b' + roman + r'\b', decimal, text)
                                return text
                            
                            game_name_roman = roman_to_decimal(game_name_filtered)
                            content_roman = roman_to_decimal(content_filtered)

                            #if game_folder == "SwordOfTheSea":
                            #    print(game_name_lower)
                            #    print(game_name_filtered)
                            #    print(game_name_roman)
                            #    print(content_filtered)
                            
                            match_found = (f'"{game_folder}"' in content or 
                                         game_name_lower in content_lower or
                                         game_name_filtered in content_filtered or
                                         game_name_roman in content_roman or
                                         any(word in content_lower for word in game_name_lower.split()) or
                                         any(word in content_filtered for word in game_name_filtered.split()) or
                                         any(word in content_roman for word in game_name_roman.split()))
                        
                        if match_found:
                            appid = manifest_file.replace("appmanifest_", "").replace(".acf", "")
                            break
                except:
                    continue
                    
            if not appid:
                continue
                
            # Look for thumbnail using appid
            app_cache_path = os.path.join(cache_dir, appid)
            if os.path.exists(app_cache_path):
                # Look for library images in subdirectories
                for img_file in ["library_600x900.jpg", "library_capsule.jpg", "library_hero.jpg", "header.jpg"]:
                    for root, dirs, files in os.walk(app_cache_path):
                        if img_file in files:
                            img_path = os.path.join(root, img_file)
                            dest_path = os.path.join(assets_dir, f"{game_folder}.jpg")
                            shutil.copy2(img_path, dest_path)
                            print(f"Copied thumbnail for {game_folder} (appid {appid}): {img_path}")
                            break
                    else:
                        continue
                    break
                break

def extract_gamepass_thumbnails():
    """Extract GamePass thumbnails from Microsoft Store cache"""
    games_dir = "../unreal-ultraplus-mods/games"
    assets_dir = "src/Assets/Thumbnails"
    
    # GamePass/Microsoft Store cache locations
    localappdata = os.environ.get('LOCALAPPDATA', '')
    if not localappdata:
        return
        
    cache_paths = [
        os.path.join(localappdata, "Packages", "Microsoft.GamingApp_*", "LocalCache", "Local", "GameArt"),
        os.path.join(localappdata, "Packages", "Microsoft.XboxGamingOverlay_*", "LocalCache")
    ]
    
    for game_folder in os.listdir(games_dir):
        game_path = os.path.join(games_dir, game_folder)
        if (not os.path.isdir(game_path) or 
            game_folder.startswith('.') or
            (GAME_WHITELIST is not None and game_folder not in GAME_WHITELIST)):
            continue
            
        # Check if already has thumbnail from Steam
        if os.path.exists(os.path.join(assets_dir, f"{game_folder}.jpg")):
            continue
            
        # Load game config
        game_config_path = os.path.join(game_path, "game_config.json")
        if not os.path.exists(game_config_path):
            continue
            
        with open(game_config_path, 'r') as f:
            config = json.load(f)
        
        # Skip if not a GamePass game
        if not config.get("gamepass", False):
            continue
            
        game_name = (config.get("game_name") or config.get("name", game_folder)).lower()
        
        # Search cache directories
        for cache_pattern in cache_paths:
            cache_base = os.path.dirname(cache_pattern)
            if not os.path.exists(cache_base):
                continue
                
            # Find matching package folders
            for pkg_folder in os.listdir(cache_base):
                if not pkg_folder.startswith("Microsoft."):
                    continue
                    
                pkg_path = os.path.join(cache_base, pkg_folder)
                cache_subdir = cache_pattern.split("*")[1] if "*" in cache_pattern else ""
                full_cache_path = os.path.join(pkg_path, cache_subdir.lstrip(os.sep))
                
                if not os.path.exists(full_cache_path):
                    continue
                    
                # Search for images
                for root, dirs, files in os.walk(full_cache_path):
                    for file in files:
                        if file.lower().endswith(('.jpg', '.png', '.jpeg')):
                            if any(term in file.lower() for term in game_name.split()):
                                src_path = os.path.join(root, file)
                                dest_path = os.path.join(assets_dir, f"{game_folder}.jpg")
                                shutil.copy2(src_path, dest_path)
                                print(f"Copied GamePass thumbnail for {game_folder}: {src_path}")
                                return

if __name__ == "__main__":
    print("Extracting Steam thumbnails...")
    extract_steam_thumbnails()
    
    print("Extracting GamePass thumbnails...")
    extract_gamepass_thumbnails()
    
    print("Thumbnail extraction complete!")