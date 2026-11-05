using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Controls;

public sealed class ConsoleKeySelector : UserControl
{
    private readonly ConsoleKeySelection _selection;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly Button _add = new() { Content = "Add another key" };

    public ConsoleKeySelector(string[] installedKeys)
    {
        _selection = new ConsoleKeySelection(installedKeys);
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = "Keys that open the console" });
        panel.Children.Add(_rows);
        panel.Children.Add(_add);
        Content = panel;
        _add.Click += (_, _) => { _selection.Add(); RenderBindings(); };
        RenderBindings();
    }

    public string GetKeyNames() => _selection.GetKeyNames();

    private void RenderBindings()
    {
        _rows.Children.Clear();
        for (var index = 0; index < _selection.Selected.Count; index++)
        {
            var bindingIndex = index;
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var choice = new ComboBox
            {
                ItemsSource = _selection.Choices,
                DisplayMemberPath = nameof(ConsoleKeyOption.DisplayName),
                SelectedItem = _selection.Selected[index],
                HorizontalAlignment = HorizontalAlignment.Stretch,
                IsTextSearchEnabled = true
            };
            AutomationProperties.SetName(choice, $"Console key {index + 1}");
            choice.SelectionChanged += (_, _) =>
            {
                if (choice.SelectedItem is ConsoleKeyOption option) _selection.Select(bindingIndex, option);
            };
            var remove = new Button { Content = "Remove", IsEnabled = _selection.CanRemove };
            AutomationProperties.SetName(remove, $"Remove console key {index + 1}");
            remove.Click += (_, _) => { _selection.Remove(bindingIndex); RenderBindings(); };
            Grid.SetColumn(remove, 1);
            row.Children.Add(choice);
            row.Children.Add(remove);
            _rows.Children.Add(row);
        }
        _add.IsEnabled = _selection.CanAdd;
        IsEnabled = _selection.IsSupported;
    }
}