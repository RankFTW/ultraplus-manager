using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using UltraPlusManager.Linux.ViewModels;

namespace UltraPlusManager.Linux.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        
        // Wire up the folder picker when DataContext is set
        DataContextChanged += OnDataContextChanged;
        
        // Subscribe to window activation for config refresh (Requirements 13.1, 13.3)
        Activated += OnWindowActivated;
    }
    
    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.RequestFolderPicker += OnRequestFolderPicker;
            viewModel.RequestZipFilePicker += OnRequestZipFilePicker;
            viewModel.ShowPresetShareCode += OnShowPresetShareCode;
            viewModel.RequestPresetImportCode += OnRequestPresetImportCode;
            viewModel.RequestShowFaq += OnRequestShowFaq;
        }
    }
    
    /// <summary>
    /// Handles window activation events to refresh configuration when window gains focus.
    /// References Windows pattern from src/Views/MainWindow.xaml.cs
    /// </summary>
    private void OnWindowActivated(object? sender, EventArgs e)
    {
        // Only refresh when window gains focus (is activated)
        // In Avalonia, the Activated event fires when the window becomes active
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
        {
            return folders[0].Path.LocalPath;
        }
        
        return null;
    }

    private async Task<string?> OnRequestZipFilePicker()
    {
        var topLevel = GetTopLevel(this);
        if (topLevel == null) return null;
        
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Mod ZIP File",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("ZIP Files") { Patterns = new[] { "*.zip" } }
            }
        });
        
        if (files.Count > 0)
        {
            return files[0].Path.LocalPath;
        }
        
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