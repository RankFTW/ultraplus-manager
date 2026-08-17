import os
import json
from game_whitelist import GAME_WHITELIST

status_file = "scripts/game_status.json"
status_data = {}

if os.path.exists(status_file):
    with open(status_file, 'r') as f:
        status_data = json.load(f)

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
    
    if game_folder not in status_data:
        status_data[game_folder] = {
            "status": status,
            "nexus": "green" if has_nexus else "red",
            "wiki": "green" if has_wiki else "red",
            "notes": ""
        }

with open(status_file, 'w') as f:
    json.dump(status_data, f, indent=2)

print(f"Updated game_status.json with {len(status_data)} games")
