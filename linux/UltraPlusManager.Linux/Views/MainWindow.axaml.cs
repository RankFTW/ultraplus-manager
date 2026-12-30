using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using UltraPlusManager.Linux.ViewModels;
using UltraPlusModManager.Models;

namespace UltraPlusManager.Linux.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        Activated += OnWindowActivated;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.RequestFolderPicker += OnRequestFolderPicker;
            viewModel.RequestManualGameLocation += OnRequestManualGameLocation;
            viewModel.RequestGenericEngine += OnRequestGenericEngine;
            viewModel.RequestArchiveFilePicker += OnRequestArchiveFilePicker;
            viewModel.ShowPresetShareCode += OnShowPresetShareCode;
            viewModel.RequestPresetImportCode += OnRequestPresetImportCode;
            viewModel.RequestShowFaq += OnRequestShowFaq;
            viewModel.RequestModSourceDialog += OnRequestModSourceDialog;
            viewModel.RequestUninstallChoice += OnRequestUninstallChoice;
            viewModel.RequestSavePresetDialog += OnRequestSavePresetDialog;
            viewModel.RequestSavedPresetLibrary += OnRequestSavedPresetLibrary;
            viewModel.RequestShowAppUpdate += OnRequestShowAppUpdate;
            viewModel.RequestConfirmClearCache += OnRequestConfirmClearCache;
            viewModel.RequestCopyToClipboard += OnRequestCopyToClipboard;
        }
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.OnWindowActivated();
        }
    }

    private async Task<string?> OnRequestFolderPicker()
    {
        var topLevel = GetTopLevel(this);
        if (topLevel == null) return null;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select Game Install Folder",
            AllowMultiple = false
        });

        if (folders.Count > 0)
            return folders[0].TryGetLocalPath() ?? folders[0].Path.LocalPath;

        return null;
    }

    private async Task<string?> OnRequestManualGameLocation()
    {
        var choice = await ShowManualChoice("Select Game Location",
            "Select the individual game's install folder (recommended), or its Windows .exe under Binaries/Win64 or WinGDK. Root launchers are resolved automatically. These generic mods target Windows games running through Proton/Wine, not native Linux binaries.",
            "Select Folder", "Select Executable");
        if (choice == 1) return await OnRequestFolderPicker();
        if (choice != 2) return null;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Game Executable",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Windows executable") { Patterns = new[] { "*.exe", "*.EXE" } } }
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private async Task<int?> OnRequestGenericEngine(string name)
    {
        var choice = await ShowManualChoice("Add Unsupported Game",
            $"Add {name}? Choose the game's engine version. Compatibility is not guaranteed. Binary files will go beside the detected executable and PAKs into the project's Content/Paks/~mods folder.",
            "UE4 — UE4_Generic", "UE5 — UE5_Generic");
        return choice == 1 ? 4 : choice == 2 ? 5 : null;
    }

    private Task<ModSourceDialogResult?> OnRequestModSourceDialog(
        Game game,
        int? currentGenericEngine,
        bool isManualGenericGame,
        string initialExecutablePath)
    {
        var dialog = new ModSourceWindow(game, currentGenericEngine, isManualGenericGame, initialExecutablePath);
        return dialog.ShowDialog<ModSourceDialogResult?>(this);
    }

    private async Task<UninstallChoice> OnRequestUninstallChoice(Game game)
    {
        if (game.IsRootOnlyMod)
        {
            var confirm = await ShowManualChoice("Uninstall Mod",
                $"Are you sure you want to uninstall the mod for {game.DisplayName}?\n\nSaved presets will remain in your Ultra+ preset library.",
                "Uninstall", null);
            return confirm == 1 ? UninstallChoice.AllWithUe4ss : UninstallChoice.Cancel;
        }

        var choice = await ShowManualChoice("Uninstall Options",
            $"Delete UE4SS files too or just Ultra+ components for {game.DisplayName}?\n\nSaved presets will remain in your Ultra+ preset library.",
            "Just Ultra+ (Keep UE4SS)", "All + UE4SS");
        return choice switch
        {
            1 => UninstallChoice.JustUltraPlus,
            2 => UninstallChoice.AllWithUe4ss,
            _ => UninstallChoice.Cancel
        };
    }

    private Task<SavePresetDialogResult?> OnRequestSavePresetDialog(string gameDisplayName) =>
        SavedPresetLibraryWindow.ShowSaveDialogAsync(this, gameDisplayName);

    private Task OnRequestSavedPresetLibrary(Game game, IReadOnlyList<SavedGamePreset> presets)
    {
        if (DataContext is not MainWindowViewModel viewModel) return Task.CompletedTask;
        var window = new SavedPresetLibraryWindow(
            game.Name,
            game.DisplayName,
            presets,
            viewModel.RestoreSavedPresetAsync,
            viewModel.DeleteSavedPresetAsync);
        return window.ShowDialog(this);
    }

    private Task OnRequestShowAppUpdate(VersionInfo versionInfo)
    {
        if (DataContext is not MainWindowViewModel viewModel) return Task.CompletedTask;
        var updateService = new AppUpdateService(new PathService());
        var window = new AppUpdateWindow(
            versionInfo,
            viewModel.AppVersion,
            updateService,
            () =>
            {
                if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                    desktop.Shutdown();
                else
                    Close();
            });
        return window.ShowDialog(this);
    }

    private async Task<bool> OnRequestConfirmClearCache()
    {
        var choice = await ShowManualChoice("Clear Cache",
            "This clears downloaded manifests, game database cache, setting overrides, FAQ cache, UE4SS download cache, and cached thumbnails.\n\nYour preferences, saved presets, manual game paths, and mod install records will be kept. Continue?",
            "Clear Cache", null);
        return choice == 1;
    }

    private async Task OnRequestCopyToClipboard(string text)
    {
        if (Clipboard != null)
            await Clipboard.SetTextAsync(text);
    }

    private Task<int> ShowManualChoice(string title, string description, string first, string? second)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 540,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#1E1E1E"))
        };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White });
        var firstButton = new Button { Content = first };
        firstButton.Click += (_, _) => dialog.Close(1);
        panel.Children.Add(firstButton);
        if (!string.IsNullOrEmpty(second))
        {
            var secondButton = new Button { Content = second };
            secondButton.Click += (_, _) => dialog.Close(2);
            panel.Children.Add(secondButton);
        }
        var cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => dialog.Close(0);
        panel.Children.Add(cancel);
        dialog.Content = panel;
        return dialog.ShowDialog<int>(this);
    }

    private async Task<string?> OnRequestArchiveFilePicker()
    {
        var topLevel = GetTopLevel(this);
        if (topLevel == null) return null;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Mod Archive",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Mod Archives (ZIP, 7z)")
                {
                    Patterns = UltraPlusModManager.Services.ModArchive.SupportedExtensions
                        .SelectMany(extension => new[] { "*" + extension, "*" + extension.ToUpperInvariant() })
                        .ToArray()
                }
            }
        });

        if (files.Count > 0)
            return files[0].TryGetLocalPath() ?? files[0].Path.LocalPath;

        return null;
    }

    private Task OnShowPresetShareCode(string code) => PresetShareWindow.ShowShareCodeAsync(this, code);

    private Task<string?> OnRequestPresetImportCode() => PresetShareWindow.ShowImportPromptAsync(this);

    private void OnRequestShowFaq()
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            FaqWindow.Show(this, viewModel.FaqEntries);
        }
    }

    private void Settings_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var settings = new SettingsWindow { DataContext = DataContext };
        settings.ShowDialog(this);
    }

    private async void ConsoleSettings_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel || viewModel.SelectedGame == null || viewModel.IsLoading)
            return;
        var game = viewModel.SelectedGame;
        try
        {
            var path = UE4SSUpdateService.ResolveUE4SSPath(game)
                ?? throw new InvalidOperationException("This game has no installed UE4SS console mod.");
            var dialog = new ConsoleSettingsWindow(game.Name, game.DisplayName, path, new PathService().GetDataPath());
            if (await dialog.ShowDialog<bool>(this))
                viewModel.StatusMessage = "Console preferences updated. Game-file changes take effect on the next launch.";
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"Console Settings failed for {game.Name}: {exception.Message}");
            viewModel.StatusMessage = "Console Settings: " + exception.Message;
        }
    }

    private async void SetupWizard_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel) return;

        var (hasDefaults, qualityPresets, otherPresets) = viewModel.GetWizardPresets();
        var canReset = viewModel.CanResetToDefaults();
        var hasHdr = viewModel.HasSetting("HDR");
        var hasDenoiser = viewModel.HasSetting("Denoiser");
        var denoiserFaq = hasDenoiser ? viewModel.FindFaqEntry("denoiser") : null;
        var systemSettings = viewModel.GetWizardCategorySettings("System");
        var customSettings = viewModel.GetWizardCategorySettings("U+ Custom");
        var postProcessingSettings = viewModel.GetWizardCategorySettings("Postprocessing");

        if (!hasDefaults && qualityPresets.Count == 0 && otherPresets.Count == 0
            && systemSettings.Count == 0 && customSettings.Count == 0 && postProcessingSettings.Count == 0)
        {
            viewModel.StatusMessage = "No presets or configurable settings are available for this game.";
            return;
        }

        var wizard = new ConfigurationWizardWindow();
        wizard.Configure(hasDefaults, canReset, qualityPresets, otherPresets, hasHdr, hasDenoiser, denoiserFaq,
            systemSettings, customSettings, postProcessingSettings);

        var applied = await wizard.ShowDialog<bool>(this);
        if (applied)
        {
            var resetFirst = wizard.GetResetRequested();
            var presets = wizard.GetSelectedPresets();
            var overrides = wizard.GetChangedSettings();
            if (resetFirst || presets.Count > 0 || overrides.Count > 0)
                viewModel.ApplyWizardConfiguration(resetFirst, presets, overrides);
        }
    }
}
