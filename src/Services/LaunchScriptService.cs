#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace UltraPlusModManager.Services
{
    /// <summary>Launches a configured Windows batch file beside the actual game executable.</summary>
    public static class LaunchScriptService
    {
        public static void ValidateFileName(string? launchScript)
        {
            if (string.IsNullOrWhiteSpace(launchScript)) return;

            // Check Windows filename rules explicitly, including when tests run on Linux.
            if (launchScript.IndexOfAny("<>:\"/\\|?*".ToCharArray()) >= 0 ||
                launchScript.Any(char.IsControl) ||
                (!launchScript.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) &&
                 !launchScript.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException(
                    "launch_script must be a .bat or .cmd filename beside the game executable, not a path or command line.");
            }
        }

        public static ProcessStartInfo? CreateStartInfo(string? executablePath, string? launchScript, string? arguments)
        {
            if (string.IsNullOrWhiteSpace(launchScript)) return null;
            ValidateFileName(launchScript);

            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                throw new InvalidOperationException("Could not locate the game executable for launch_script. Select the game executable again using the game path override.");

            var executableDirectory = Path.GetDirectoryName(Path.GetFullPath(executablePath))!;
            var scriptPath = Path.Combine(executableDirectory, launchScript);
            if (!File.Exists(scriptPath))
                throw new FileNotFoundException(
                    $"Configured launch script was not found: {scriptPath}. Install a U+ package containing this script or place it beside the game executable.", scriptPath);

            Debug.WriteLine($"LaunchScriptService: launching {scriptPath}");
            return new ProcessStartInfo
            {
                FileName = scriptPath,
                WorkingDirectory = executableDirectory,
                Arguments = arguments ?? string.Empty,
                UseShellExecute = true
            };
        }
    }
}