import os
import json
import sys

GAME_WHITELIST = [
    "Avowed", "Bloodlines2", "Borderlands4", "CallistoProtocol", "CronosTheNewDawn",
    "Cyberpunk2077", "EchoesOfTheEnd", "EternalStrands", "Expedition33", "Everspace2",
    "FallenOrder", "ForeverSkies", "Ghostrunner2", "Grounded2", "HellIsUs",
    "Hogwarts", "ImmortalsOfAveum", "LiesOfP", "LordsOfTheFallen", "LostSoulAside",
    "MafiaTheOldCountry", "MetalEden", "MetalGearSolidDelta", "NinjaGaiden2", "Oblivion",
    "OfAshAndSteel", "Persona3Reload", "ProjectSilverfish", "Remnant2", "Returnal",
    "Robocop", "RobocopUnfinishedBusiness", "Runescape", "SilentHill2", "SilentHillF",
    "SpeciesUnknown", "SquirrelWithAGun", "Stalker2", "StellarBlade", "StillWakesTheDeep",
    "Survivor", "SwordOfTheSea", "TheAlters", "TheForeverWinter", "TheLastCaretaker",
    "TheOuterWorlds2", "TitanQuest2", "TormentedSouls2", "Voidbreaker", "Voidtrain",
    "Wuchang", "Wukong", "Witchfire"
]

STATUS_MAP = {"green": "✅", "yellow": "⚠️", "red": "        "}

def generate_table():
    status_file = "scripts/game_status.json"
    if not os.path.exists(status_file):
        print(f"Error: {status_file} not found")
        print("Create a JSON file with format: {\"GameFolder\": {\"status\": \"green/yellow/red\", \"notes\": \"...\"}}")
        sys.exit(1)
    
    with open(status_file, 'r') as f:
        status_data = json.load(f)
    
    games_data = []
    
    for game_folder in GAME_WHITELIST:
        game_path = os.path.join("game_configs/games", game_folder)
        game_config_path = os.path.join(game_path, "game_config.json")
        
        if not os.path.exists(game_config_path):
            continue
        
        with open(game_config_path, 'r') as f:
            config = json.load(f)
        
        game_info = status_data.get(game_folder, {})
        status_key = game_info.get("status", "red")
        nexus_key = game_info.get("nexus", "red")
        wiki_key = game_info.get("wiki", "red")
        
        nexus_url = config.get('nexus_url', '')
        wiki_url = config.get('wiki_url', '')
        
        games_data.append({
            "name": config.get("full_name", game_folder),
            "status": STATUS_MAP.get(status_key, "❌"),
            "nexus": f"{STATUS_MAP.get(nexus_key, '❌')} [Link]({nexus_url})" if nexus_url else STATUS_MAP.get(nexus_key, "❌"),
            "wiki": f"{STATUS_MAP.get(wiki_key, '❌')} [Link]({wiki_url})" if wiki_url else STATUS_MAP.get(wiki_key, "❌"),
            "notes": game_info.get("notes", "")
        })
    
    # Generate markdown table
    md = "| Game | Status | Nexus | Wiki | Notes |\n"
    md += "|------|--------|-------|------|-------|\n"
    
    for game in games_data:
        md += f"| {game['name']} | {game['status']} | {game['nexus']} | {game['wiki']} | {game['notes']} |\n"
    
    with open("GAMES_TABLE.md", 'w', encoding='utf-8') as f:
        f.write(md)
    
    print(f"Generated table with {len(games_data)} games -> GAMES_TABLE.md")

if __name__ == "__main__":
    generate_table()
