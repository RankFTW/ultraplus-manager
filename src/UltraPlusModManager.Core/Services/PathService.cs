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

            // A portable install lives outside any protected install location.
            // If it's installed under a "Program Files" folder (on ANY drive) or
            // the local Data folder isn't writable, use per-user AppData instead.
            if (IsProtectedInstallLocation(appDir))
            {
                _dataPath = GetAppDataPath();
            }
            else
            {
                var portableData = Path.Combine(appDir, "Data");
                _dataPath = CanWriteTo(portableData) ? portableData : GetAppDataPath();
            }

            Directory.CreateDirectory(_dataPath);
            return _dataPath;
        }

        private static string GetAppDataPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "UltraPlusManager");
        }

        /// <summary>
        /// Detects whether the application is installed under a write-protected
        /// system location. This matches a "Program Files" or "Program Files (x86)"
        /// directory segment on ANY drive, not just the system drive, because the
        /// SpecialFolder APIs only ever return the system drive's paths.
        /// </summary>
        private static bool IsProtectedInstallLocation(string appDir)
        {
            try
            {
                var fullPath = Path.GetFullPath(appDir);

                foreach (var segment in fullPath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                {
                    if (segment.Equals("Program Files", StringComparison.OrdinalIgnoreCase) ||
                        segment.Equals("Program Files (x86)", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // If we can't reason about the path, fall through to the writability check.
            }

            return false;
        }

        /// <summary>
        /// Verifies the directory can actually be written to. Catches cases where an
        /// install location is protected but not named "Program Files" (e.g. a
        /// read-only drive or a locked-down custom folder).
        /// </summary>
        private static bool CanWriteTo(string directory)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var probeFile = Path.Combine(directory, ".write_test_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probeFile, string.Empty);
                File.Delete(probeFile);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
