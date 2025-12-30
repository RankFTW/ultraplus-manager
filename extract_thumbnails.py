#!/usr/bin/env python3
import os
import json
import shutil
from pathlib import Path

# Whitelist of games to include. Set to None to include all games.
GAME_WHITELIST = [
    "Avowed",
    "Bloodlines2",
    "Borderlands4",
    "CallistoProtocol",
    "CronosTheNewDawn",
    "Cyberpunk2077",
    "EchoesOfTheEnd",
    "EternalStrands",
    "Expedition33",
    "Everspace2",
    "FallenOrder",
    "ForeverSkies",
    "Ghostrunner2",
    "Grounded2",
    "HellIsUs",
    "Hogwarts",
    "ImmortalsOfAveum",
    "LiesOfP",
    "LordsOfTheFallen",
    "LostSoulAside",
    "MafiaTheOldCountry",
    "MetalEden",
    "MetalGearSolidDelta",
    "NinjaGaiden2",
    "Oblivion",
    "OfAshAndSteel",
    "Persona3Reload",
    "PizzaBandit",
    "ProjectSilverfish",
    "Remnant2",
    "Returnal",
    "Robocop",
    "RobocopUnfinishedBusiness",
    "Runescape",
    "SilentHill2",
    "SilentHillF",
    "SpeciesUnknown",
    "SquirrelWithAGun",
    "Stalker2",
    "StellarBlade",
    "StillWakesTheDeep",
    "Survivor",
    "SwordOfTheSea",
    "TheAlters",
    "TheForeverWinter",
    "TheLastCaretaker",
    "TheOuterWorlds2",
    "TitanQuest2",
    "TormentedSouls2",
    "Voidbreaker",
    "Voidtrain",
    "Wuchang",
    "Wukong",
    "Witchfire"
]

def extract_steam_thumbnails():
    """Extract Steam thumbnails and copy to assets folder"""
    games_dir = "game_configs/games"
    assets_dir = "Assets/Thumbnails"
    
    # Create assets directory
    os.makedirs(assets_dir, exist_ok=True)
    
    # Steam paths to check
    steam_paths = [
        r"C:\Program Files (x86)\Steam",
        r"E:\Steam",
        r"D:\Steam"
    ]
    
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
                
            steamapps_dir = os.path.join(steam_path, "steamapps")
            cache_dir = os.path.join(steam_path, "appcache", "librarycache")
            
            if not os.path.exists(steamapps_dir) or not os.path.exists(cache_dir):
                continue
                
            # Find appid by matching game folder in manifest files
            appid = None
            manifest_files = [f for f in os.listdir(steamapps_dir) if f.startswith("appmanifest_") and f.endswith(".acf")]
            
            for manifest_file in manifest_files:
                manifest_path = os.path.join(steamapps_dir, manifest_file)
                try:
                    with open(manifest_path, 'r', encoding='utf-8', errors='ignore') as f:
                        content = f.read()
                        # Check if this manifest contains our game folder or game name
                        content_lower = content.lower()
                        game_name_lower = game_name.lower()
                        
                        # Filter special characters for better matching
                        import re
                                                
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
    games_dir = "../ultra-plus-modding-process/games"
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