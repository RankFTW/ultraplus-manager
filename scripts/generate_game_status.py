import os
import json
from game_whitelist import GAME_WHITELIST

status_data = {}

for game_folder in GAME_WHITELIST:
    game_path = os.path.join("game_configs/games", game_folder)
    game_config_path = os.path.join(game_path, "game_config.json")
    dev_config_path = os.path.join(game_path, "dev_config.json")
    
    has_nexus = False
    has_wiki = False
    
    if os.path.exists(game_config_path):
        with open(game_config_path, 'r') as f:
            config = json.load(f)
            has_nexus = bool(config.get("nexus_url"))
            has_wiki = bool(config.get("wiki_url"))
    
    status = "green" if os.path.exists(dev_config_path) else "yellow"
    status_data[game_folder] = {
        "status": status,
        "nexus": "green" if has_nexus else "red",
        "wiki": "green" if has_wiki else "red",
        "notes": ""
    }

with open("scripts/game_status.json", 'w') as f:
    json.dump(status_data, f, indent=2)

print(f"Generated game_status.json with {len(status_data)} games")
