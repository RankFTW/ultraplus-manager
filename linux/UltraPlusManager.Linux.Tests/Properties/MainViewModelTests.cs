using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.ViewModels;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for MainWindowViewModel.
/// Feature: avalonia-linux-port
/// </summary>
public class MainViewModelTests
{
    /// <summary>
    /// Property 4: Search Filter Correctness
    /// For any search text, all games in the filtered list should contain
    /// the search text in their DisplayName (case-insensitive).
    /// Validates: Requirements 2.5
    /// </summary>
    [Property(MaxTest = 50)]
    public bool SearchFilter_AllResultsContainSearchText(NonEmptyString searchText)
    {
        // Filter to printable characters
        var search = new string(searchText.Get.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (string.IsNullOrEmpty(search)) return true;

        var viewModel = new MainWindowViewModel();
        
        // Add some test games
        var games = new[]
        {
            new Game { Name = "Game1", DisplayName = "Cyberpunk 2077", IsInstalled = true },
            new Game { Name = "Game2", DisplayName = "Hogwarts Legacy", IsInstalled = true },
            new Game { Name = "Game3", DisplayName = "Lies of P", IsInstalled = false },
            new Game { Name = "Game4", DisplayName = "Stalker 2", IsInstalled = false },
            new Game { Name = "Game5", DisplayName = "Silent Hill 2", IsInstalled = true }
        };

        foreach (var game in games)
        {
            viewModel.AllGames.Add(game);
        }

        // Apply search filter
        viewModel.SearchText = search;

        // Verify all results in InstalledGames and NotInstalledGames contain search text
        var allFiltered = viewModel.InstalledGames.Concat(viewModel.NotInstalledGames);
        foreach (var game in allFiltered)
        {
            var containsInDisplayName = game.DisplayName?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
            var containsInName = game.Name?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
            
            if (!containsInDisplayName && !containsInName)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Empty search text shows all games.
    /// </summary>
    [Fact]
    public void SearchFilter_EmptyText_ShowsAllGames()
    {
        var viewModel = new MainWindowViewModel();
        
        var games = new[]
        {
            new Game { Name = "Game1", DisplayName = "Cyberpunk 2077", IsInstalled = true },
            new Game { Name = "Game2", DisplayName = "Hogwarts Legacy", IsInstalled = true },
            new Game { Name = "Game3", DisplayName = "Lies of P", IsInstalled = false }
        };

        foreach (var game in games)
        {
            viewModel.AllGames.Add(game);
        }

        // First set a search text to trigger filtering, then clear it
        viewModel.SearchText = "test";
        viewModel.SearchText = "";

        // Total filtered games should equal all games
        var totalFiltered = viewModel.InstalledGames.Count + viewModel.NotInstalledGames.Count;
        Assert.Equal(3, totalFiltered);
    }

    /// <summary>
    /// Search is case-insensitive.
    /// </summary>
    [Fact]
    public void SearchFilter_CaseInsensitive()
    {
        var viewModel = new MainWindowViewModel();
        
        viewModel.AllGames.Add(new Game { Name = "Game1", DisplayName = "Cyberpunk 2077", IsInstalled = true });

        viewModel.SearchText = "CYBERPUNK";

        Assert.Single(viewModel.InstalledGames);
        Assert.Equal("Cyberpunk 2077", viewModel.InstalledGames[0].DisplayName);
    }

    /// <summary>
    /// Search with no matches returns empty list.
    /// </summary>
    [Fact]
    public void SearchFilter_NoMatches_ReturnsEmpty()
    {
        var viewModel = new MainWindowViewModel();
        
        viewModel.AllGames.Add(new Game { Name = "Game1", DisplayName = "Cyberpunk 2077", IsInstalled = true });

        viewModel.SearchText = "xyz123";

        Assert.Empty(viewModel.InstalledGames);
        Assert.Empty(viewModel.NotInstalledGames);
    }

    /// <summary>
    /// Property 15: ViewModel Property Change Notification
    /// Setting properties should raise PropertyChanged events.
    /// Validates: Requirements 7.2
    /// </summary>
    [Fact]
    public void PropertyChanged_SearchText_RaisesEvent()
    {
        var viewModel = new MainWindowViewModel();
        var propertyChanged = false;

        viewModel.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName == nameof(viewModel.SearchText))
                propertyChanged = true;
        };

        viewModel.SearchText = "test";

        Assert.True(propertyChanged);
    }

    /// <summary>
    /// SelectedGame property raises PropertyChanged.
    /// </summary>
    [Fact]
    public void PropertyChanged_SelectedGame_RaisesEvent()
    {
        var viewModel = new MainWindowViewModel();
        var propertyChanged = false;

        viewModel.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName == nameof(viewModel.SelectedGame))
                propertyChanged = true;
        };

        viewModel.SelectedGame = new Game { Name = "Test", DisplayName = "Test Game" };

        Assert.True(propertyChanged);
    }

    /// <summary>
    /// IsLoading property raises PropertyChanged.
    /// </summary>
    [Fact]
    public void PropertyChanged_IsLoading_RaisesEvent()
    {
        var viewModel = new MainWindowViewModel();
        var propertyChanged = false;

        viewModel.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName == nameof(viewModel.IsLoading))
                propertyChanged = true;
        };

        viewModel.IsLoading = true;

        Assert.True(propertyChanged);
    }

    /// <summary>
    /// StatusMessage property raises PropertyChanged.
    /// </summary>
    [Fact]
    public void PropertyChanged_StatusMessage_RaisesEvent()
    {
        var viewModel = new MainWindowViewModel();
        var propertyChanged = false;

        viewModel.PropertyChanged += (sender, args) =>
        {
            if (args.PropertyName == nameof(viewModel.StatusMessage))
                propertyChanged = true;
        };

        viewModel.StatusMessage = "Test message";

        Assert.True(propertyChanged);
    }

    /// <summary>
    /// Commands are not null.
    /// </summary>
    [Fact]
    public void Commands_AreNotNull()
    {
        var viewModel = new MainWindowViewModel();

        Assert.NotNull(viewModel.RefreshGamesCommand);
        Assert.NotNull(viewModel.SyncDatabaseCommand);
        Assert.NotNull(viewModel.SaveConfigCommand);
        Assert.NotNull(viewModel.ApplyPresetCommand);
        Assert.NotNull(viewModel.DeletePresetCommand);
    }
}
