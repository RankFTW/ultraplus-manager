using System;
using System.IO;

namespace UltraPlusModManager.Services
{
    public static class PathService
    {
        private static string _dataPath;
        
        public static string GetDataPath()
        {
            if (_dataPath != null) return _dataPath;
            
            var appDir = AppDomain.CurrentDomain.BaseDirectory;
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            
            var isPortable = !appDir.StartsWith(programFiles, StringComparison.OrdinalIgnoreCase) &&
                           !appDir.StartsWith(programFilesX86, StringComparison.OrdinalIgnoreCase);
            
            _dataPath = isPortable 
                ? Path.Combine(appDir, "Data")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusManager");
            
            Directory.CreateDirectory(_dataPath);
            return _dataPath;
        }
    }
}
