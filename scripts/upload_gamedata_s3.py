import boto3
import json
import os
import hashlib
from datetime import datetime
from dotenv import load_dotenv

load_dotenv()

def upload_gamedata_to_s3(bucket_name='ultra-plus-mods'):
    """Upload gamedata.json to S3"""
    s3 = boto3.client('s3')
    
    gamedata_path = "./gamedata.json"
    if not os.path.exists(gamedata_path):
        print(f"Error: {gamedata_path} not found")
        return False
    
    key = "gamedata.json"
    
    try:
        s3.upload_file(gamedata_path, bucket_name, key)
        
        # Get file info
        file_size = os.path.getsize(gamedata_path)
        with open(gamedata_path, 'rb') as f:
            file_hash = hashlib.sha256(f.read()).hexdigest()
        
        url = f"https://{bucket_name}.s3.amazonaws.com/{key}"
        
        print(f"✓ Uploaded gamedata.json")
        print(f"  URL: {url}")
        print(f"  Size: {file_size} bytes")
        print(f"  SHA256: {file_hash}")
        
        return True
    except Exception as e:
        print(f"✗ Failed to upload gamedata.json: {e}")
        return False

if __name__ == "__main__":
    success = upload_gamedata_to_s3()
    if success:
        print("Game data uploaded successfully")
    else:
        print("Game data upload failed")