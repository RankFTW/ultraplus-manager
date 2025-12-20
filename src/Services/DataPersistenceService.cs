using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace UltraPlusModManager.Services
{
    public class DataPersistenceService
    {
        private readonly string _appDataPath;

        public DataPersistenceService()
        {
            _appDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusModManager");
            Directory.CreateDirectory(_appDataPath);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "Types used are preserved")]
        public async Task SaveDataAsync<T>(string fileName, T data)
        {
            var filePath = Path.Combine(_appDataPath, fileName);
            var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(filePath, json);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "Types used are preserved")]
        public async Task<T> LoadDataAsync<T>(string fileName) where T : new()
        {
            var filePath = Path.Combine(_appDataPath, fileName);
            if (!File.Exists(filePath))
                return new T();

            try
            {
                var json = await File.ReadAllTextAsync(filePath);
                return JsonSerializer.Deserialize<T>(json) ?? new T();
            }
            catch
            {
                return new T();
            }
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "Types used are preserved")]
        public void SaveData<T>(string fileName, T data)
        {
            var filePath = Path.Combine(_appDataPath, fileName);
            var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(filePath, json);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "Types used are preserved")]
        public T LoadData<T>(string fileName) where T : new()
        {
            var filePath = Path.Combine(_appDataPath, fileName);
            if (!File.Exists(filePath))
                return new T();

            try
            {
                var json = File.ReadAllText(filePath);
                return JsonSerializer.Deserialize<T>(json) ?? new T();
            }
            catch
            {
                return new T();
            }
        }

        public string GetDataPath(string fileName = "")
        {
            return string.IsNullOrEmpty(fileName) ? _appDataPath : Path.Combine(_appDataPath, fileName);
        }
        
        public void ClearAllData()
        {
            try
            {
                if (Directory.Exists(_appDataPath))
                {
                    Directory.Delete(_appDataPath, true);
                    Directory.CreateDirectory(_appDataPath);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error clearing cache: {ex.Message}");
                throw;
            }
        }
    }
}