using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UltraPlusModManager.Services
{
    public static class UE4SSSignatureCleanup
    {
        private const string SignatureDirectoryName = "UE4SS_Signatures";

        public static bool IsSignaturePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var pathSegments = path.Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, '\\', '/' },
                StringSplitOptions.RemoveEmptyEntries);

            foreach (var pathSegment in pathSegments)
            {
                if (pathSegment.Equals(SignatureDirectoryName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static int SynchronizeSignatureDirectories(
            IEnumerable<string> currentSignatureFiles,
            IPathResolutionService pathService)
        {
            if (currentSignatureFiles == null)
            {
                return 0;
            }

            var signatureFilesByDirectory = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var currentSignatureFile in currentSignatureFiles)
            {
                if (!IsSignaturePath(currentSignatureFile))
                {
                    continue;
                }

                var resolvedCurrentPath = pathService?.ResolvePath(currentSignatureFile) ?? currentSignatureFile;
                var fullCurrentPath = Path.GetFullPath(resolvedCurrentPath);
                var signatureDirectory = FindSignatureDirectory(fullCurrentPath);
                if (string.IsNullOrEmpty(signatureDirectory))
                {
                    continue;
                }

                if (!signatureFilesByDirectory.TryGetValue(signatureDirectory, out var expectedFiles))
                {
                    expectedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    signatureFilesByDirectory[signatureDirectory] = expectedFiles;
                }

                expectedFiles.Add(fullCurrentPath);
            }

            var deletedCount = 0;

            foreach (var signatureDirectoryEntry in signatureFilesByDirectory)
            {
                var signatureDirectory = signatureDirectoryEntry.Key;
                if (!Directory.Exists(signatureDirectory))
                {
                    continue;
                }

                foreach (var existingFile in Directory.GetFiles(signatureDirectory, "*", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(existingFile).Contains(ArchiveInstallTransaction.BackupSuffixPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (signatureDirectoryEntry.Value.Contains(Path.GetFullPath(existingFile)))
                    {
                        continue;
                    }

                    try
                    {
                        var attrs = File.GetAttributes(existingFile);
                        if ((attrs & FileAttributes.ReadOnly) != 0)
                            File.SetAttributes(existingFile, attrs & ~FileAttributes.ReadOnly);
                    }
                    catch { }

                    File.Delete(existingFile);
                    deletedCount++;
                }

                foreach (var subdirectory in Directory.GetDirectories(signatureDirectory, "*", SearchOption.AllDirectories)
                             .OrderByDescending(path => path.Length))
                {
                    if (!Directory.EnumerateFileSystemEntries(subdirectory).Any())
                    {
                        Directory.Delete(subdirectory);
                    }
                }
            }

            return deletedCount;
        }

        private static string FindSignatureDirectory(string signatureFilePath)
        {
            var directory = Path.GetDirectoryName(signatureFilePath);

            while (!string.IsNullOrEmpty(directory))
            {
                if (Path.GetFileName(directory).Equals(SignatureDirectoryName, StringComparison.OrdinalIgnoreCase))
                {
                    return Path.GetFullPath(directory);
                }

                directory = Path.GetDirectoryName(directory);
            }

            return string.Empty;
        }
    }
}