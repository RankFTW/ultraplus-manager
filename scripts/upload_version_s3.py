import boto3
import json
import os
import hashlib
from datetime import datetime
from dotenv import load_dotenv

load_dotenv()

def upload_version_to_s3(bucket_name='ultra-plus-mods'):
    """Upload version metadata and installer to S3"""
    s3 = boto3.client('s3')
    
    # Read version from csproj
    version = None
    with open("UltraPlusModManager.csproj", 'r') as f:
        for line in f:
            if '<AssemblyVersion>' in line:
                version = line.split('>')[1].split('<')[0]
                break
    
    if not version:
        print("Error: Could not find version in csproj")
        return False
    
    # Read changelog
    changelog = ""
    changelog_path = "CHANGELOG.md"
    if os.path.exists(changelog_path):
        with open(changelog_path, 'r', encoding='utf-8') as f:
            changelog = f.read()
    
    # Find installer
    installer_path = "./installer/UltraPlusManager-Setup.exe"
    if not os.path.exists(installer_path):
        print(f"Error: {installer_path} not found")
        return False
    
    try:
        # Upload installer
        installer_key = f"installers/UltraPlusManager-Setup-{version}.exe"
        s3.upload_file(installer_path, bucket_name, installer_key)
        
        # Calculate hash
        with open(installer_path, 'rb') as f:
            file_hash = hashlib.sha256(f.read()).hexdigest()
        
        file_size = os.path.getsize(installer_path)
        
        # Create version metadata
        version_data = {
            "version": version,
            "releaseDate": datetime.utcnow().isoformat() + "Z",
            "installerUrl": f"https://d25cpafae92g0h.cloudfront.net/{installer_key}",
            "installerSize": file_size,
            "sha256": file_hash,
            "changelog": changelog
        }
        
        # Upload version metadata
        version_key = "version.json"
        s3.put_object(
            Bucket=bucket_name,
            Key=version_key,
            Body=json.dumps(version_data, indent=2),
            ContentType='application/json'
        )
        
        print(f"✓ Uploaded version {version}")
        print(f"  Installer: {version_data['installerUrl']}")
        print(f"  Size: {file_size} bytes")
        print(f"  SHA256: {file_hash}")
        
        return True
    except Exception as e:
        print(f"✗ Failed to upload: {e}")
        return False

if __name__ == "__main__":
    success = upload_version_to_s3()
    if success:
        print("Version uploaded successfully")
    else:
        print("Version upload failed")
