import json

with open("./gamedata.json", 'r', encoding='utf-8') as f:
    data = json.load(f)

minified = json.dumps(data, separators=(',', ':'), ensure_ascii=False)

with open("./gamedata.min.json", 'w', encoding='utf-8') as f:
    f.write(minified)

original_size = len(open("./gamedata.json", 'rb').read())
minified_size = len(minified.encode('utf-8'))
savings = ((original_size - minified_size) / original_size) * 100

print(f"Original: {original_size:,} bytes")
print(f"Minified: {minified_size:,} bytes")
print(f"Savings: {savings:.1f}%")
