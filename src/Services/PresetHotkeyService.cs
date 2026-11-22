using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public sealed class PresetHotkeyService : IDisposable
    {
        private readonly IntPtr _window;
        private readonly GamePresetLibraryService _library = new();
        private readonly Dictionary<int, List<SavedGamePreset>> _registrations = new();
        private bool _applying;
        private bool _suspended;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        public PresetHotkeyService(IntPtr window) => _window = window;

        public string SetSuspended(bool suspended)
        {
            _suspended = suspended;
            return Refresh();
        }

        public string Refresh(bool probeRegistration = false)
        {
            Dispose();
            if (_suspended && !probeRegistration) return null;
            var failures = new List<string>();
            var id = 9100;
            foreach (var group in _library.GetAllPresets()
                .Where(preset => preset.HotkeyKey != 0)
                .GroupBy(preset => (preset.HotkeyModifiers, preset.HotkeyKey)))
            {
                var preset = group.First();
                if (GamePresetLibraryService.IsSupportedHotkey(preset.HotkeyModifiers, preset.HotkeyKey) &&
                    RegisterHotKey(_window, id, preset.HotkeyModifiers | 0x4000, preset.HotkeyKey))
                    _registrations.Add(id, group.ToList());
                else
                    failures.AddRange(group.Select(item => $"{item.GameDisplayName}: {item.Name}"));
                id++;
            }
            var error = failures.Count == 0 ? null : "Shortcut unavailable (already in use or reserved): " + string.Join(", ", failures);
            if (error != null) Debug.WriteLine(error);
            return error;
        }

        public string Assign(SavedGamePreset preset, uint modifiers, uint key)
        {
            var original = _library.GetPreset(preset.GameKey, preset.Name);
            if (original == null) return "The saved preset no longer exists.";
            try
            {
                _library.SetHotkey(preset.GameKey, preset.Name, modifiers, key);
                var error = Refresh(probeRegistration: true);
                if (key != 0 && !_registrations.Values.SelectMany(items => items).Any(item =>
                    string.Equals(item.GameKey, preset.GameKey, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.Name, preset.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    _library.SetHotkey(preset.GameKey, preset.Name, original.HotkeyModifiers, original.HotkeyKey);
                    Refresh();
                    return error;
                }
                preset.HotkeyModifiers = key == 0 ? 0 : modifiers;
                preset.HotkeyKey = key;
                return null;
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"Preset shortcut assignment failed: {exception}");
                return exception.Message;
            }
            finally
            {
                if (_suspended) Dispose();
            }
        }

        public async Task HandleAsync(int id, Func<SavedGamePreset, string, Task> apply)
        {
            if (_suspended || _applying || !_registrations.TryGetValue(id, out var presets)) return;
            _applying = true;
            try
            {
                GetWindowThreadProcessId(GetForegroundWindow(), out var processId);
                using var process = Process.GetProcessById((int)processId);
                var path = process.MainModule?.FileName;
                if (string.IsNullOrEmpty(path)) return;
                // The application callback checks each preset's game executable against this
                // foreground path before writing settings; unrelated games remain untouched.
                foreach (var preset in presets) await apply(preset, path);
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"Preset shortcut application failed: {exception}");
            }
            finally { _applying = false; }
        }

        public void Dispose()
        {
            foreach (var id in _registrations.Keys) UnregisterHotKey(_window, id);
            _registrations.Clear();
        }
    }
}