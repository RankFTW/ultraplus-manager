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
            "nexus": (STATUS_MAP.get(nexus_key, "❌"), nexus_url),
            "wiki": (STATUS_MAP.get(wiki_key, "❌"), wiki_url),
            "notes": game_info.get("notes", "")
        })
    
    # Generate HTML
    html = "<!DOCTYPE html><html><head><style>\n"
    html += "body { font-family: 'Segoe UI', sans-serif; margin: 20px; background: #1e1e1e; color: #fff; }\n"
    html += "h1 { color: #fff; }\n"
    html += "table { width: 100%; border-collapse: collapse; margin-top: 20px; }\n"
    html += "th { background: #8C55F4; color: white; padding: 12px; text-align: left; font-weight: 600; }\n"
    html += "td { padding: 10px; border-bottom: 1px solid #333; }\n"
    html += "tr:hover { background: #2a2a2a; }\n"
    html += "a { color: #8C55F4; text-decoration: none; }\n"
    html += "a:hover { text-decoration: underline; }\n"
    html += "</style></head><body>\n"
    html += "<h1>Supported Games</h1>\n"
    html += "<table><thead><tr><th>Game</th><th>Status</th><th>Nexus</th><th>Wiki</th><th>Notes</th></tr></thead><tbody>\n"
    
    for game in games_data:
        nexus_icon, nexus_url = game['nexus']
        wiki_icon, wiki_url = game['wiki']
        nexus_cell = f"<a href='{nexus_url}'>{nexus_icon}</a>" if nexus_url else nexus_icon
        wiki_cell = f"<a href='{wiki_url}'>{wiki_icon}</a>" if wiki_url else wiki_icon
        html += f"<tr><td>{game['name']}</td><td>{game['status']}</td><td>{nexus_cell}</td><td>{wiki_cell}</td><td>{game['notes']}</td></tr>\n"
    
    html += "</tbody></table></body></html>"
    
    with open("GAMES_TABLE.html", 'w', encoding='utf-8') as f:
        f.write(html)
    
    print(f"Generated table with {len(games_data)} games -> GAMES_TABLE.html")

if __name__ == "__main__":
    generate_table()
