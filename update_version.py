import argparse
import os
import re
import sys


def parse_version(path):
    with open(path, 'r', encoding='utf-8-sig') as f:
        version = f.read().strip()

    if not version:
        print(f'Error: {path} is empty')
        sys.exit(1)

    parts = version.split('.')
    if len(parts) < 2 or len(parts) > 4 or not all(p.isdigit() for p in parts):
        print(f'Error: Invalid version format in {path}: {version}')
        sys.exit(1)

    four_part = '.'.join((parts + ['0', '0', '0', '0'])[:4])
    return version, four_part


def update_csproj(csproj_path, version, four_part):
    with open(csproj_path, 'r', encoding='utf-8') as f:
        csproj = f.read()

    if '<Version>' in csproj:
        csproj = re.sub(r'<Version>[\d.]+</Version>', f'<Version>{version}</Version>', csproj)
    if '<AssemblyVersion>' in csproj:
        csproj = re.sub(r'<AssemblyVersion>[\d.]+</AssemblyVersion>', f'<AssemblyVersion>{four_part}</AssemblyVersion>', csproj)
    if '<FileVersion>' in csproj:
        csproj = re.sub(r'<FileVersion>[\d.]+</FileVersion>', f'<FileVersion>{four_part}</FileVersion>', csproj)

    with open(csproj_path, 'w', encoding='utf-8') as f:
        f.write(csproj)


def update_windows():
    version, four_part = parse_version('Version.txt')
    update_csproj('UltraPlusModManager.csproj', version, four_part)

    with open('installer.iss', 'r', encoding='utf-8') as f:
        iss = f.read()
    iss = re.sub(r'AppVersion=[\d.]+', f'AppVersion={version}', iss)
    iss = re.sub(r'VersionInfoVersion=[\d.]+', f'VersionInfoVersion={four_part}', iss)
    iss = re.sub(r'VersionInfoProductVersion=[\d.]+', f'VersionInfoProductVersion={four_part}', iss)
    with open('installer.iss', 'w', encoding='utf-8') as f:
        f.write(iss)

    print(f'Updated Windows to version {version} ({four_part})')
    return version


def update_linux(sync_from_windows=False):
    linux_version_file = os.path.join('linux', 'Version.txt')
    linux_csproj = os.path.join('linux', 'UltraPlusManager.Linux', 'UltraPlusManager.Linux.csproj')

    if sync_from_windows:
        win_version, _ = parse_version('Version.txt')
        with open(linux_version_file, 'w', encoding='utf-8') as f:
            f.write(win_version)

    version_source = linux_version_file if os.path.exists(linux_version_file) else 'Version.txt'
    version, four_part = parse_version(version_source)
    if os.path.exists(linux_csproj):
        update_csproj(linux_csproj, version, four_part)
        print(f'Updated Linux to version {version} ({four_part})')


def main():
    parser = argparse.ArgumentParser(description='Sync version metadata into project files.')
    parser.add_argument('--linux', action='store_true', help='Update only the Linux project from linux/Version.txt.')
    parser.add_argument('--sync-linux', action='store_true', help='Copy Version.txt into linux/Version.txt and update both Windows and Linux.')
    args = parser.parse_args()

    if args.linux:
        update_linux(sync_from_windows=False)
    else:
        update_windows()
        if os.path.exists(os.path.join('linux', 'UltraPlusManager.Linux', 'UltraPlusManager.Linux.csproj')):
            update_linux(sync_from_windows=args.sync_linux)


if __name__ == '__main__':
    main()
