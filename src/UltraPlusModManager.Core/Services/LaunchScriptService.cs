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
        private static readonly char[] DisallowedFileNameChars = "<>:\"/\\|?*&%^!;=".ToCharArray();
        private static readonly char[] DisallowedArgumentChars = "&|<>^%!;\r\n".ToCharArray();

        public static void ValidateFileName(string? launchScript)
        {
            if (string.IsNullOrWhiteSpace(launchScript)) return;

            // Check Windows filename and cmd.exe metacharacter rules explicitly, including when tests run on Linux.
            if (char.IsWhiteSpace(launchScript[0]) ||
                char.IsWhiteSpace(launchScript[^1]) ||
                launchScript.IndexOfAny(DisallowedFileNameChars) >= 0 ||
                launchScript.Any(char.IsControl) ||
                (!launchScript.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) &&
                 !launchScript.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)) ||
                launchScript.Length <= 4)
            {
                throw new InvalidDataException(
                    "launch_script must be a .bat or .cmd filename beside the game executable, not a path or command line.");
            }
        }

        public static void ValidateArguments(string? arguments)
        {
            if (string.IsNullOrEmpty(arguments)) return;
            if (arguments.IndexOfAny(DisallowedArgumentChars) >= 0 || arguments.Any(char.IsControl))
            {
                throw new InvalidDataException("Launch arguments contain unsafe shell characters.");
            }
        }

        public static ProcessStartInfo? CreateStartInfo(string? executablePath, string? launchScript, string? arguments)
        {
            if (string.IsNullOrWhiteSpace(launchScript)) return null;
            ValidateFileName(launchScript);
            ValidateArguments(arguments);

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