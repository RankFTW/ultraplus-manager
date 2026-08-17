using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class ModService
    {
        private readonly string _scriptsPath;

        public ModService(string scriptsPath)
        {
            _scriptsPath = scriptsPath;
        }

        public async Task<bool> InstallMod(Game game)
        {
            try
            {
                var createModScript = Path.Combine(_scriptsPath, "create_mod.py");
                var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = "python",
                        Arguments = $"\"{createModScript}\" \"{game.Name}\"",
                        WorkingDirectory = _scriptsPath,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    }
                };

                process.Start();
                await process.WaitForExitAsync();
                return process.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        public async Task<bool> UpdateMod(Game game, bool mergeConfig = true)
        {
            if (mergeConfig)
            {
                BackupConfig(game);
            }

            var success = await InstallMod(game);

            if (success && mergeConfig)
            {
                RestoreConfig(game);
            }

            return success;
        }

        public bool UninstallMod(Game game)
        {
            try
            {
                var pakPath = GamePathService.GetPakModsPath(game);
                var ue4ssPath = GamePathService.GetUE4SSPath(game);

                if (Directory.Exists(pakPath))
                {
                    Directory.Delete(pakPath, true);
                }

                if (ue4ssPath != null && Directory.Exists(ue4ssPath))
                {
                    Directory.Delete(ue4ssPath, true);
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private void BackupConfig(Game game)
        {
            var configPath = GamePathService.GetConfigPath(game);
            if (configPath != null && File.Exists(configPath))
            {
                var backupPath = configPath + ".backup";
                File.Copy(configPath, backupPath, true);
            }
        }

        private void RestoreConfig(Game game)
        {
            var configPath = GamePathService.GetConfigPath(game);
            if (configPath != null)
            {
                var backupPath = configPath + ".backup";
                
                if (File.Exists(backupPath))
                {
                    if (File.Exists(configPath))
                    {
                        MergeConfigs(backupPath, configPath);
                    }
                    File.Delete(backupPath);
                }
            }
        }

        private void MergeConfigs(string backupPath, string currentPath)
        {
            if (!currentPath.EndsWith("UltraPlusConfig.ini", StringComparison.OrdinalIgnoreCase))
                return;

            var backupLines = File.ReadAllLines(backupPath);
            var currentLines = File.ReadAllLines(currentPath);
            
            var merged = new List<string>(currentLines);
            
            foreach (var line in backupLines)
            {
                if (line.StartsWith("user_") && !merged.Any(l => l.StartsWith(line.Split('=')[0])))
                {
                    merged.Add(line);
                }
            }
            
            File.WriteAllLines(currentPath, merged);
        }


    }
}