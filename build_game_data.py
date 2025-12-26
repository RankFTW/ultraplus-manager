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
        terms = [game_folder]
        ue_terms = []  # Separate list for UE game path terms (lowest priority)
        
        if game_folder in game_configs:
            game_name = game_configs[game_folder].get('game_name', '')
            full_name = game_configs[game_folder].get('full_name', '')
            ue_game_path = game_configs[game_folder].get('ue_game_path', '')
            
            # Add full names and compound terms only (avoid single words)
            if game_name and len(game_name) > 3:
                terms.append(game_name)
                if ' ' in game_name:
                    terms.append(game_name.replace(' ', ''))
                if ':' in game_name:
                    terms.append(game_name.replace(':', '-'))
                terms.append(normalize_name(game_name))
            
            if full_name and full_name != game_name and len(full_name) > 3:
                terms.append(full_name)
                if ' ' in full_name:
                    terms.append(full_name.replace(' ', ''))
                if ':' in full_name:
                    terms.append(full_name.replace(':', '-'))
                terms.append(normalize_name(full_name))
            
            # Add UE game path to separate list (lowest priority)
            if ue_game_path and len(ue_game_path) > 3 and ue_game_path not in ['Game', 'b1']:
                ue_terms.append(ue_game_path)
                ue_terms.append(normalize_name(ue_game_path))
        
        # Add normalized folder name
        terms.append(normalize_name(game_folder))
        
        # Add specific compound search terms only
        if game_folder == "SilentHill2":
            terms.extend(["SILENT HILL 2", "SilentHill", "silenthill", "silenthill2"])
        elif game_folder == "Hogwarts":
            terms.extend(["Hogwarts Legacy", "HogwartsLegacy", "hogwartslegacy"])
        elif game_folder == "Wukong":
            terms.extend(["BlackMythWukong", "BlackMyth", "blackmythwukong", "blackmyth"])
        elif game_folder == "Stalker2":
            terms.extend(["S.T.A.L.K.E.R. 2 Heart of Chornobyl", "STALKER", "stalker2"])
        elif game_folder == "Robocop":
            terms.extend(["RoboCop Rogue City", "robocoprogue", "robocoprogueCity"])
        elif game_folder == "RobocopUnfinishedBusiness":
            terms.extend(["RoboCop Rogue City - Unfinished Business", "robocoprogue", "unfinishedbusiness"])
        elif game_folder == "TitanQuest2":
            terms.extend(["Titan Quest II", "titanquest", "titanquestii"])
        elif game_folder == "EchoesOfTheEnd":
            terms.extend(["Echoes_of_the_End", "echoesoftheend"])
        elif game_folder == "SenuasSagaHellblade2":
            terms.extend(["Senua's Saga Hellblade II", "senuassaga", "hellblade2"])
        elif game_folder == "ImmortalsOfAveum":
            terms.extend(["Immortals of Aveum", "immortalsofaveum"])
        elif game_folder == "LittleNightmares3":
            terms.extend(["Little Nightmares III", "Little Nightmares"])
        
        # Filter out short/generic terms and remove duplicates
        terms = list(set(term for term in terms if term.strip() and len(term) > 2 and term.lower() not in ['game', 'the', 'of', 'and', 'ii', '2']))
        ue_terms = list(set(term for term in ue_terms if term.strip() and len(term) > 2 and term.lower() not in ['game', 'the', 'of', 'and', 'ii', '2']))
        
        # Combine with UE terms at the end (lowest priority)
        search_terms[game_folder] = terms + ue_terms
    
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