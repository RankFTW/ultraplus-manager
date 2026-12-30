using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.ViewModels
{
    public class SettingsViewModel : INotifyPropertyChanged
    {
        private readonly DataPersistenceService _dataService;
        private bool _showCategories;
        private bool _hideDescriptions;
        private double _fontSize;
        private bool _overlayHotkeyEnabled;
        private string _overlayHotkeyText;
        private int _highlightDurationIndex;
        private static readonly int[] HighlightDurations = { 5, 10, 30, 60, 120, -1 };
        public string[] HighlightDurationOptions { get; } = new[] { "5 seconds", "10 seconds", "30 seconds", "1 minute", "2 minutes", "Always" };
        public int HighlightDurationIndex
        {
            get => _highlightDurationIndex;
            set
            {
                if (value < 0 || value >= HighlightDurations.Length || value == _highlightDurationIndex) return;
                _highlightDurationIndex = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.SettingHighlightDurationSeconds = HighlightDurations[value];
                _dataService.SaveData("preferences.json", preferences);
                if (App.MainWindow.Content is Views.MainPage page)
                    page.ViewModel.UpdateSettingHighlightDuration(HighlightDurations[value]);
                OnPropertyChanged();
            }
        }

        public bool ShowCategories
        {
            get => _showCategories;
            set
            {
                _showCategories = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.ShowCategories = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
            }
        }
        
        public bool HideDescriptions
        {
            get => _hideDescriptions;
            set
            {
                _hideDescriptions = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.HideDescriptions = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
            }
        }
        
        public double FontSize
        {
            get => _fontSize;
            set
            {
                _fontSize = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.FontSize = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
                UpdateAppFontSize?.Invoke(value);
            }
        }
        
        public bool OverlayHotkeyEnabled
        {
            get => _overlayHotkeyEnabled;
            set
            {
                _overlayHotkeyEnabled = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.OverlayHotkeyEnabled = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
                Views.MainWindow.UpdateHotkey();
            }
        }
        
        public string OverlayHotkeyText
        {
            get => _overlayHotkeyText;
            set
            {
                _overlayHotkeyText = value;
                OnPropertyChanged();
            }
        }
        
        public static Action<double> UpdateAppFontSize;
        

        // ----- UE4SS batch update state -----
        private bool _isUpdatingUE4SS;
        private double _ue4ssUpdateProgress;
        private string _ue4ssUpdateStatus;

        public bool IsUpdatingUE4SS
        {
            get => _isUpdatingUE4SS;
            set
            {
                _isUpdatingUE4SS = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanUpdateUE4SS));
            }
        }

        public bool CanUpdateUE4SS => !_isUpdatingUE4SS;

        public double UE4SSUpdateProgress
        {
            get => _ue4ssUpdateProgress;
            set { _ue4ssUpdateProgress = value; OnPropertyChanged(); }
        }

        public string UE4SSUpdateStatus
        {
            get => _ue4ssUpdateStatus;
            set { _ue4ssUpdateStatus = value; OnPropertyChanged(); }
        }


        public string AppVersion { get; }
        public string BuildDate { get; }

        public ICommand BackCommand { get; }
        public ICommand ClearCacheCommand { get; }
        public ICommand ChangeHotkeyCommand { get; }
        public ICommand UpdateAllUE4SSCommand { get; }
        public SettingsViewModel()
        {
            _dataService = new DataPersistenceService();
            
            var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
            _showCategories = preferences.ShowCategories;
            _highlightDurationIndex = Array.IndexOf(HighlightDurations,
                SettingHighlightPolicy.NormalizeDuration(preferences.SettingHighlightDurationSeconds));
            _hideDescriptions = preferences.HideDescriptions;
            _fontSize = preferences.FontSize > 0 ? preferences.FontSize : 14;
            _overlayHotkeyEnabled = preferences.OverlayHotkeyEnabled;
            _overlayHotkeyText = GetHotkeyText(preferences.OverlayHotkeyModifiers, preferences.OverlayHotkeyKey);

            var version = Assembly.GetExecutingAssembly().GetName().Version;
            AppVersion = version != null ? $"{version.Major}.{version.Minor}.{version.Build}" : "1.0.0";
            var exePath = Environment.ProcessPath;
            BuildDate = !string.IsNullOrEmpty(exePath) && File.Exists(exePath)
                ? File.GetLastWriteTime(exePath).ToString("yyyy-MM-dd")
                : DateTime.Now.ToString("yyyy-MM-dd");

            BackCommand = new RelayCommand(() => NavigateBack());
            ClearCacheCommand = new RelayCommand(async () => await ClearCache());
            ChangeHotkeyCommand = new RelayCommand(async () => await ChangeHotkey());
            UpdateAllUE4SSCommand = new RelayCommand(async () => await UpdateAllUE4SS());
        }

        private void NavigateBack()
        {
            var mainWindow = (Views.MainWindow)App.MainWindow;
            var mainPage = (Views.MainPage)mainWindow.Content;
            mainPage.NavigateBack();
            
            // Reload config when returning from settings
            if (mainPage.DataContext is MainViewModel mainViewModel)
            {
                // Update cached preferences
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                mainViewModel.ShowCategories = preferences.ShowCategories;
                mainViewModel.HideDescriptions = preferences.HideDescriptions;
                mainViewModel.ForceRefreshConfigCommand?.Execute(null);
            }
        }
        
        private async System.Threading.Tasks.Task ClearCache()
        {
            var xamlRoot = App.MainWindow?.Content?.XamlRoot;
            if (xamlRoot == null) return;

            var confirm = new Microsoft.UI.Xaml.Controls.ContentDialog
            {
                Title = "Clear Cache",
                Content = "This clears downloaded manifests, game database cache, setting overrides, FAQ cache, UE4SS download cache, and cached thumbnails.\n\nYour preferences, saved presets, manual game paths, and mod install records will be kept. Continue?",
                PrimaryButtonText = "Clear Cache",
                CloseButtonText = "Cancel",
                XamlRoot = xamlRoot
            };

            if (await confirm.ShowAsync() != Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
                return;

            try
            {
                _dataService.ClearCache();
                
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Cache Cleared",
                    Content = "Cached downloads and metadata have been cleared. Your presets, preferences, and mod install records were preserved.",
                    CloseButtonText = "OK",
                    XamlRoot = xamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Error",
                    Content = $"Failed to clear cache: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = xamlRoot
                };
                await dialog.ShowAsync();
            }
        }
        
        /// <summary>
        /// Updates UE4SS.dll for every detected game that has UltraPlus installed via
        /// UE4SS. Fetches the latest experimental build once and replaces only the dll,
        /// reporting progress and a final summary. Shows a warning before starting.
        /// </summary>
        private async System.Threading.Tasks.Task UpdateAllUE4SS()
        {
            if (IsUpdatingUE4SS) return;

            // Find games that currently have UltraPlus installed through UE4SS off the UI thread.
            System.Collections.Generic.List<Models.Game> ue4ssGames;
            try
            {
                ue4ssGames = await System.Threading.Tasks.Task.Run(() =>
                {
                    var gameDetectionService = new GameDetectionService();
                    return gameDetectionService.DetectGames()
                        .Where(g => g.HasUltraPlusUE4SS)
                        .ToList();
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"UpdateAllUE4SS: detection failed: {ex.Message}");
                await ShowMessage("Update Failed", $"Could not detect games: {ex.Message}");
                return;
            }

            if (ue4ssGames.Count == 0)
            {
                await ShowMessage("No Games Found", "No games with UE4SS were detected.");
                return;
            }

            var confirm = new Microsoft.UI.Xaml.Controls.ContentDialog
            {
                Title = "Update UE4SS for All Games",
                Content = $"This will update UE4SS.dll with the latest experimental build for " +
                          $"{ue4ssGames.Count} game(s).\n\nThis has not been verified to work with every game " +
                          $"and may cause issues in older games/versions of U+. It may improve mod stability. Continue?",
                PrimaryButtonText = "Update All",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };

            if (await confirm.ShowAsync() != Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
                return;

            IsUpdatingUE4SS = true;
            UE4SSUpdateProgress = 0;
            UE4SSUpdateStatus = "Fetching latest UE4SS build...";

            try
            {
                var service = new UE4SSUpdateService();
                var progress = new Progress<UE4SSBatchProgress>(p =>
                {
                    UE4SSUpdateProgress = p.Total > 0 ? (double)p.Completed / p.Total * 100 : 0;
                    UE4SSUpdateStatus = p.Completed >= p.Total
                        ? $"Completed {p.Total} game(s)."
                        : $"Updating {p.CurrentGame} ({p.Completed + 1}/{p.Total})...";
                });

                var results = await System.Threading.Tasks.Task.Run(
                    () => service.UpdateAllGamesAsync(ue4ssGames, progress));

                var succeeded = results.Count(r => r.Success);
                var failed = results.Where(r => !r.Success).ToList();

                var summary = $"Updated UE4SS for {succeeded} of {ue4ssGames.Count} game(s).";
                if (failed.Count > 0)
                {
                    var details = string.Join("\n", failed.Select(f => $"• {f.GameDisplayName}: {f.Message}"));
                    summary += $"\n\nFailed:\n{details}";
                }

                await ShowMessage("UE4SS Update Complete", summary);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"UpdateAllUE4SS error: {ex.Message}");
                await ShowMessage("Update Failed", $"An error occurred: {ex.Message}");
            }
            finally
            {
                IsUpdatingUE4SS = false;
                UE4SSUpdateProgress = 0;
                UE4SSUpdateStatus = string.Empty;
            }
        }

        private async System.Threading.Tasks.Task ShowMessage(string title, string content)
        {
            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog
            {
                Title = title,
                Content = content,
                CloseButtonText = "OK",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private async System.Threading.Tasks.Task ChangeHotkey()
        {
            var textBox = new Microsoft.UI.Xaml.Controls.TextBox { IsReadOnly = true, PlaceholderText = "Press keys..." };
            
            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
            {
                Title = "Press New Hotkey",
                Content = textBox,
                PrimaryButtonText = "Save",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            
            uint modifiers = 0;
            uint key = 0;
            
            textBox.PreviewKeyDown += (s, e) =>
            {
                e.Handled = true;
                if (e.Key is Windows.System.VirtualKey.Control or Windows.System.VirtualKey.LeftControl or Windows.System.VirtualKey.RightControl
                    or Windows.System.VirtualKey.Shift or Windows.System.VirtualKey.LeftShift or Windows.System.VirtualKey.RightShift
                    or Windows.System.VirtualKey.Menu or Windows.System.VirtualKey.LeftMenu or Windows.System.VirtualKey.RightMenu
                    or Windows.System.VirtualKey.LeftWindows or Windows.System.VirtualKey.RightWindows)
                {
                    return;
                }

                modifiers = 0;
                if ((Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0)
                    modifiers |= 0x0002;
                if ((Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0)
                    modifiers |= 0x0004;
                if ((Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Menu) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0)
                    modifiers |= 0x0001;
                
                key = (uint)e.Key;
                textBox.Text = GetHotkeyText(modifiers, key);
            };
            
            var result = await dialog.ShowAsync();
            if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary && key != 0)
            {
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.OverlayHotkeyModifiers = modifiers;
                preferences.OverlayHotkeyKey = key;
                _dataService.SaveData("preferences.json", preferences);
                OverlayHotkeyText = GetHotkeyText(modifiers, key);
                Views.MainWindow.UpdateHotkey();
            }
        }
        
        private string GetHotkeyText(uint modifiers, uint key)
        {
            var parts = new System.Collections.Generic.List<string>();
            if ((modifiers & 0x0002) != 0) parts.Add("Ctrl");
            if ((modifiers & 0x0004) != 0) parts.Add("Shift");
            if ((modifiers & 0x0001) != 0) parts.Add("Alt");
            parts.Add(((Windows.System.VirtualKey)key).ToString());
            return string.Join("+", parts);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}