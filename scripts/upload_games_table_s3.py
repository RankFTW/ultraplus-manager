import boto3
import os
import hashlib
from dotenv import load_dotenv

load_dotenv()

def upload_games_table_to_s3(bucket_name='ultra-plus-mods'):
    """Upload GAMES_TABLE.html to S3"""
    s3 = boto3.client('s3')
    
    table_path = "./GAMES_TABLE.html"
    if not os.path.exists(table_path):
        print(f"Error: {table_path} not found")
        return False
    
    key = "GAMES_TABLE.html"
    
    try:
        s3.upload_file(table_path, bucket_name, key)
        
        file_size = os.path.getsize(table_path)
        with open(table_path, 'rb') as f:
            file_hash = hashlib.sha256(f.read()).hexdigest()
        
        url = f"https://{bucket_name}.s3.amazonaws.com/{key}"
        
        print(f"✓ Uploaded GAMES_TABLE.html")
        print(f"  URL: {url}")
        print(f"  Size: {file_size} bytes")
        print(f"  SHA256: {file_hash}")
        
        return True
    except Exception as e:
        print(f"✗ Failed to upload GAMES_TABLE.html: {e}")
        return False

if __name__ == "__main__":
    success = upload_games_table_to_s3()
    if success:
        print("Games table uploaded successfully")
    else:
        print("Games table upload failed")
