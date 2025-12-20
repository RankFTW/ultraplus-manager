import re

with open('Version.txt', 'r', encoding='utf-8-sig') as f:
    version = f.read().strip()

if not version:
    print('Error: Version.txt is empty')
    exit(1)

# Update .csproj
with open('UltraPlusModManager.csproj', 'r', encoding='utf-8') as f:
    csproj = f.read()
csproj = re.sub(r'<AssemblyVersion>[\d.]+</AssemblyVersion>', f'<AssemblyVersion>{version}.0</AssemblyVersion>', csproj)
csproj = re.sub(r'<FileVersion>[\d.]+</FileVersion>', f'<FileVersion>{version}.0</FileVersion>', csproj)
with open('UltraPlusModManager.csproj', 'w', encoding='utf-8') as f:
    f.write(csproj)

# Update installer.iss
with open('installer.iss', 'r', encoding='utf-8') as f:
    iss = f.read()
iss = re.sub(r'AppVersion=[\d.]+', f'AppVersion={version}', iss)
iss = re.sub(r'VersionInfoVersion=[\d.]+', f'VersionInfoVersion={version}.0', iss)
with open('installer.iss', 'w', encoding='utf-8') as f:
    f.write(iss)

print(f'Updated to version {version}')
