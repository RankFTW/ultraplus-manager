import os
import json
import sys
import re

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

def normalize_name(name):
    """Remove special characters and spaces for better matching"""
    return re.sub(r'[^a-zA-Z0-9]', '', name.lower())

def build_game_data():
    games_dir = "game_configs/games"
    output_file = "src/Data/GeneratedGameData.cs"
    
    game_configs = {}
    dev_configs = {}
    search_terms = {}
    
    # Load .gitignore patterns
    gitignore_patterns = set()
    gitignore_path = os.path.join(games_dir, ".gitignore")
    if os.path.exists(gitignore_path):
        with open(gitignore_path, 'r') as f:
            for line in f:
                line = line.strip()
                if line and not line.startswith('#'):
                    gitignore_patterns.add(line.rstrip('/'))
    
    # Scan games directory
    for game_folder in os.listdir(games_dir):
        game_path = os.path.join(games_dir, game_folder)
        if (not os.path.isdir(game_path) or 
            game_folder.startswith('.') or 
            game_folder == 'Z_GAME_TEMPLATE' or
            game_folder in gitignore_patterns or
            (GAME_WHITELIST is not None and game_folder not in GAME_WHITELIST)):
            continue
            
        # Load game_config.json
        game_config_path = os.path.join(game_path, "game_config.json")
        if os.path.exists(game_config_path):
            with open(game_config_path, 'r') as f:
                config = json.load(f)
                
                # Scan for addons in paks and addons folders
                addons = []
                for addon_folder in ["paks", "addons"]:
                    folder_path = os.path.join(game_path, addon_folder)
                    if os.path.exists(folder_path):
                        for folder_name in os.listdir(folder_path):
                            item_path = os.path.join(folder_path, folder_name)
                            if os.path.isdir(item_path):
                                addons.append({
                                    'name': folder_name,
                                    'filename': folder_name,
                                    'description': ''
                                })
                if addons:
                    config['addons'] = addons
                
                game_configs[game_folder] = config
                
        # Load dev_config.json
        dev_config_path = os.path.join(game_path, "dev_config.json")
        if os.path.exists(dev_config_path):
            with open(dev_config_path, 'r') as f:
                dev_config = json.load(f)
                processed_config = {}
                
                # Process regular executable path
                if 'executable_path' in dev_config:
                    exe_path = dev_config['executable_path']
                    parts = exe_path.replace('\\', '/').split('/')
                    try:
                        # Try Steam path first
                        common_idx = next(i for i, part in enumerate(parts) if part.lower() == 'common')
                        relative_path = '/'.join(parts[common_idx+2:])
                        processed_config['exe'] = relative_path
                    except StopIteration:
                        try:
                            # Try EA Games path
                            ea_idx = next(i for i, part in enumerate(parts) if part.lower() == 'ea games')
                            relative_path = '/'.join(parts[ea_idx+2:])
                            processed_config['exe'] = relative_path
                        except StopIteration:
                            try:
                                # Try GOG Galaxy path
                                games_idx = next(i for i, part in enumerate(parts) if part.lower() == 'games')
                                relative_path = '/'.join(parts[games_idx+2:])
                                processed_config['exe'] = relative_path
                            except StopIteration:
                                pass
                
                # Process GamePass executable path
                if 'gamepass_executable_path' in dev_config:
                    gp_exe_path = dev_config['gamepass_executable_path']
                    parts = gp_exe_path.replace('\\', '/').split('/')
                    try:
                        xbox_idx = next(i for i, part in enumerate(parts) if part.lower() == 'xboxgames')
                        relative_path = '/'.join(parts[xbox_idx+2:])
                        processed_config['gamepass_exe'] = relative_path
                    except StopIteration:
                        pass
                
                # Extract install folder names
                if 'game_install_path' in dev_config:
                    install_path = dev_config['game_install_path']
                    folder_name = os.path.basename(install_path.rstrip('\\/'))
                    if folder_name:
                        processed_config['install_folder'] = folder_name
                        
                if 'gamepass_install_path' in dev_config:
                    gp_install_path = dev_config['gamepass_install_path']
                    folder_name = os.path.basename(gp_install_path.rstrip('\\/'))
                    if folder_name:
                        processed_config['gamepass_install_folder'] = folder_name
                
                # Process DLSS DLL path
                if 'dlss_dll_path' in dev_config:
                    dlss_path = dev_config['dlss_dll_path']
                    parts = dlss_path.replace('\\', '/').split('/')
                    try:
                        # Try Steam path first
                        common_idx = next(i for i, part in enumerate(parts) if part.lower() == 'common')
                        relative_path = '/'.join(parts[common_idx+2:])
                        processed_config['dlss_dll_path'] = relative_path
                    except StopIteration:
                        try:
                            # Try EA Games path
                            ea_idx = next(i for i, part in enumerate(parts) if part.lower() == 'ea games')
                            relative_path = '/'.join(parts[ea_idx+2:])
                            processed_config['dlss_dll_path'] = relative_path
                        except StopIteration:
                            try:
                                # Try GOG Galaxy path
                                games_idx = next(i for i, part in enumerate(parts) if part.lower() == 'games')
                                relative_path = '/'.join(parts[games_idx+2:])
                                processed_config['dlss_dll_path'] = relative_path
                            except StopIteration:
                                pass
                
                if processed_config:
                    dev_configs[game_folder] = processed_config
                
        # Generate focused search terms to avoid false detections
        terms_set = set()
        ue_terms_set = set()
        
        # Add the folder name (most reliable) unless it's too generic
        if game_folder not in ["Survivor", "Robocop"]:
            terms_set.add(game_folder)
        
        if game_folder in game_configs:
            game_name = game_configs[game_folder].get('game_name', '')
            full_name = game_configs[game_folder].get('full_name', '')
            ue_game_path = game_configs[game_folder].get('ue_game_path', '')
            install_folder = dev_configs.get(game_folder, {}).get('install_folder', '')
            
            # Add install_folder (this is the actual directory name from dev_config)
            if install_folder and len(install_folder) > 3:
                terms_set.add(install_folder)
            
            # Only add multi-word names or compound terms (avoid single words)
            if game_name and len(game_name) > 3:
                if ' ' in game_name or len(game_name) > 8:  # Multi-word or long enough to be specific
                    terms_set.add(game_name)
                    if ' ' in game_name:
                        terms_set.add(game_name.replace(' ', ''))
                    if ':' in game_name:
                        terms_set.add(game_name.replace(':', '-'))
            
            if full_name and full_name != game_name and len(full_name) > 3:
                if ' ' in full_name or len(full_name) > 8:
                    terms_set.add(full_name)
                    if ' ' in full_name:
                        terms_set.add(full_name.replace(' ', ''))
                    if ':' in full_name:
                        terms_set.add(full_name.replace(':', '-'))
            
            # UE game path excluded from search terms to avoid false positives
        
        # Add specific compound search terms only (curated list)
        if game_folder == "SilentHill2":
            terms_set.update(["SILENT HILL 2", "Silent Hill 2", "SilentHill", "SHProto"])
        elif game_folder == "Hogwarts":
            terms_set.update(["Hogwarts Legacy", "HogwartsLegacy"])
        elif game_folder == "Wukong":
            terms_set.update(["Black Myth: Wukong", "BlackMythWukong", "BlackMyth"])
        elif game_folder == "Stalker2":
            terms_set.update(["S.T.A.L.K.E.R. 2 Heart of Chornobyl", "S.T.A.L.K.E.R. 2: Heart of Chornobyl"])
        elif game_folder == "Robocop":
            terms_set.update(["RoboCop: Rogue City", "RoboCop Rogue City"])
        elif game_folder == "RobocopUnfinishedBusiness":
            terms_set.update(["RoboCop Rogue City - Unfinished Business", "RoboCop: Rogue City - Unfinished Business"])
        elif game_folder == "TitanQuest2":
            terms_set.update(["Titan Quest II", "Titan Quest II: Revenge of the Titans"])
        elif game_folder == "Cyberpunk2077":
            terms_set.update(["Cyberpunk 2077", "Cyberpunk2077"])
        elif game_folder == "FallenOrder":
            terms_set.update(["Star Wars Jedi: Fallen Order", "Jedi Fallen Order", "JediFallenOrder"])
        elif game_folder == "Survivor":
            terms_set.update(["Star Wars Jedi: Survivor", "Star Wars Jedi Survivor"])
        elif game_folder == "StillWakesTheDeep":
            terms_set.update(["Still Wakes The Deep"])
        elif game_folder == "SwordOfTheSea":
            terms_set.update(["Sword of the Sea"])
        elif game_folder == "TheLastCaretaker":
            terms_set.update(["The Last Caretaker", "Voyage"])
        elif game_folder == "TheOuterWorlds2":
            terms_set.update(["The Outer Worlds 2"])
        elif game_folder == "Wuchang":
            terms_set.update(["Wuchang: Fallen Feathers", "Wuchang Fallen Feathers"])
        elif game_folder == "Runescape":
            terms_set.update(["RuneScape"])
        
        # Filter: remove generic single words, short terms, and common words
        generic_words = {'game', 'the', 'of', 'and', 'ii', 'iii', '2', '3', 'city', 'quest', 'world', 'wars', 'hill', 'souls'}
        
        def is_valid_term(term):
            normalized = term.lower().strip()
            # Must be longer than 5 chars OR contain spaces/special chars (compound terms)
            if len(normalized) <= 5 and ' ' not in term and ':' not in term and '-' not in term:
                return False
            # Reject if it's a generic single word
            if normalized in generic_words:
                return False
            return True
        
        terms = [t for t in terms_set if is_valid_term(t)]
        
        # Remove duplicates while preserving order
        # Keep both original and normalized versions for better matching
        seen = set()
        unique_terms = []
        for term in terms:
            term_lower = term.lower()
            if term_lower not in seen:
                seen.add(term_lower)
                unique_terms.append(term)
        
        search_terms[game_folder] = unique_terms
    
    # Generate portable JSON file
    game_data = {
        "Version": "0.0.0",
        "SupportedGames": {},
        "GameSearchTerms": {}
    }
    
    for game_key, config in game_configs.items():
        game_config = {
            "game_name": config.get("game_name", game_key),
            "full_name": config.get("full_name", ""),
            "ue_game_path": config.get("ue_game_path", ""),
            "nexus_url": config.get("nexus_url", ""),
            "wiki_url": config.get("wiki_url", ""),
            "gamepass": config.get("gamepass", False),
            "no_pak": config.get("no_pak", False),
            "no_ue4ss": config.get("no_ue4ss", False),
            "install_root_only": config.get("flags", {}).get("install_root_only", False),
            "mod_filename_prefix": config.get("mod_filename_prefix", ""),
            "addons": []
        }
        
        if 'addons' in config and config['addons']:
            for addon in config['addons']:
                game_config['addons'].append({
                    "Name": addon["name"],
                    "FileName": addon["filename"],
                    "Description": addon["description"]
                })
        
        if game_key in dev_configs:
            if 'exe' in dev_configs[game_key]:
                game_config['exe_path'] = dev_configs[game_key]['exe']
            if 'gamepass_exe' in dev_configs[game_key]:
                game_config['gamepass_exe_path'] = dev_configs[game_key]['gamepass_exe']
            if 'install_folder' in dev_configs[game_key]:
                game_config['install_folder'] = dev_configs[game_key]['install_folder']
            if 'gamepass_install_folder' in dev_configs[game_key]:
                game_config['gamepass_install_folder'] = dev_configs[game_key]['gamepass_install_folder']
            if 'dlss_dll_path' in dev_configs[game_key]:
                game_config['dlss_dll_path'] = dev_configs[game_key]['dlss_dll_path']
        
        game_data["SupportedGames"][game_key] = game_config
    
    for game_key, terms in search_terms.items():
        game_data["GameSearchTerms"][game_key] = terms
    
    # Write portable JSON file
    json_output_file = "gamedata.json"
    with open(json_output_file, 'w') as f:
        json.dump(game_data, f, indent=2)
    
    print(f"Generated portable game data: {json_output_file}")
    
    # Copy to installer directory for updater
    installer_gamedata = os.path.join("installer", "gamedata.json")
    os.makedirs("installer", exist_ok=True)
    import shutil
    shutil.copy2(json_output_file, installer_gamedata)
    print(f"Copied game data to installer: {installer_gamedata}")
    
    # Generate C# code
    cs_code = f"""using System.Collections.Generic;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Data
{{
    public static class GeneratedGameData
    {{
        public static readonly Dictionary<string, GameConfig> SupportedGames = new()
        {{
"""
    
    for game_key, config in game_configs.items():
        cs_code += f'            ["{game_key}"] = new() {{ '
        cs_code += f'game_name = "{config.get("game_name", game_key)}", '
        cs_code += f'full_name = "{config.get("full_name", "")}", '
        cs_code += f'ue_game_path = "{config.get("ue_game_path", "")}", '
        cs_code += f'nexus_url = "{config.get("nexus_url", "")}", '
        cs_code += f'gamepass = {str(config.get("gamepass", False)).lower()}, '
        cs_code += f'no_pak = {str(config.get("no_pak", False)).lower()}, '
        cs_code += f'no_ue4ss = {str(config.get("no_ue4ss", False)).lower()}, '
        cs_code += f'install_root_only = {str(config.get("flags", {}).get("install_root_only", False)).lower()}, '
        cs_code += f'mod_filename_prefix = "{config.get("mod_filename_prefix", "")}"'
        
        # Add addons if they exist
        if 'addons' in config and config['addons']:
            cs_code += ', addons = new List<GameAddon> { '
            for addon in config['addons']:
                cs_code += f'new GameAddon {{ Name = "{addon["name"]}", FileName = "{addon["filename"]}", Description = "{addon["description"]}" }}, '
            cs_code = cs_code.rstrip(', ') + ' }'
        else:
            cs_code += ', addons = new List<GameAddon>()'
        if game_key in dev_configs:
            if 'exe' in dev_configs[game_key]:
                cs_code += f', exe_path = "{dev_configs[game_key]["exe"]}"'
            if 'gamepass_exe' in dev_configs[game_key]:
                cs_code += f', gamepass_exe_path = "{dev_configs[game_key]["gamepass_exe"]}"'
            if 'install_folder' in dev_configs[game_key]:
                cs_code += f', install_folder = "{dev_configs[game_key]["install_folder"]}"'
            if 'gamepass_install_folder' in dev_configs[game_key]:
                cs_code += f', gamepass_install_folder = "{dev_configs[game_key]["gamepass_install_folder"]}"'
            if 'dlss_dll_path' in dev_configs[game_key]:
                cs_code += f', dlss_dll_path = "{dev_configs[game_key]["dlss_dll_path"]}"'
        cs_code += ' },\n'
    
    cs_code += """        };
        
        public static readonly Dictionary<string, string[]> GameSearchTerms = new()
        {
"""
    
    for game_key, terms in search_terms.items():
        terms_str = ', '.join(f'"{term}"' for term in terms)
        cs_code += f'            ["{game_key}"] = new[] {{ {terms_str} }},\n'
    
    cs_code += """        };
    }
}"""
    
    # Write to file
    os.makedirs(os.path.dirname(output_file), exist_ok=True)
    with open(output_file, 'w') as f:
        f.write(cs_code)
    
    print(f"Generated embedded game data for {len(game_configs)} games")

if __name__ == "__main__":
    build_game_data()