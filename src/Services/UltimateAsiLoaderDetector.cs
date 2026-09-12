#nullable enable

using System;
using System.Diagnostics;
using System.IO;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Detects the Ultimate ASI Loader prerequisite declared by an add-on description and verifies
    /// the loader from the version metadata of DLLs beside the game executable.
    /// </summary>
    public static class UltimateAsiLoaderDetector
    {
        public const string ProductDescription = "Ultimate ASI Loader";

        public static bool IsRequiredByAddonDescription(string? addonDescription)
        {
            return addonDescription?.Contains(
                ProductDescription,
                StringComparison.OrdinalIgnoreCase) == true;
        }

        /// <summary>
        /// Finds a DLL whose Windows file description identifies it as Ultimate ASI Loader.
        /// The filename is deliberately not used because supported proxy names include version.dll
        /// and winmm.dll.
        /// </summary>
        public static string? FindLoaderPath(
            string? binaryFolder,
            Func<string, string?>? fileDescriptionReader = null)
        {
            if (string.IsNullOrWhiteSpace(binaryFolder) || !Directory.Exists(binaryFolder))
            {
                return null;
            }

            fileDescriptionReader ??= ReadFileDescription;

            try
            {
                foreach (var dllPath in Directory.EnumerateFiles(
                             binaryFolder,
                             "*.dll",
                             SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        var fileDescription = fileDescriptionReader(dllPath);
                        if (fileDescription?.Contains(
                                ProductDescription,
                                StringComparison.OrdinalIgnoreCase) == true)
                        {
                            return dllPath;
                        }
                    }
                    catch (Exception ex) when (
                        ex is IOException ||
                        ex is UnauthorizedAccessException ||
                        ex is System.ComponentModel.Win32Exception ||
                        ex is ArgumentException)
                    {
                        Debug.WriteLine(
                            $"Unable to inspect ASI loader candidate '{dllPath}': {ex.Message}");
                    }
                }
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is DirectoryNotFoundException)
            {
                Debug.WriteLine(
                    $"Unable to search for Ultimate ASI Loader in '{binaryFolder}': {ex.Message}");
            }

            return null;
        }

        private static string? ReadFileDescription(string dllPath)
        {
            return FileVersionInfo.GetVersionInfo(dllPath).FileDescription;
        }
    }
}