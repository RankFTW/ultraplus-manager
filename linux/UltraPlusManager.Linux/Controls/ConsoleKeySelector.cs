using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using UltraPlusModManager.Models;

namespace UltraPlusManager.Linux.Controls;

public sealed class ConsoleKeySelector : UserControl
{
    private readonly ConsoleKeySelection _selection;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly Button _add = new() { Content = "Add another key" };

    public ConsoleKeySelector(string[]? installedKeys)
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
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var choice = new ComboBox
            {
                ItemsSource = _selection.Choices,
                DisplayMemberBinding = new Binding(nameof(ConsoleKeyOption.DisplayName)),
                SelectedItem = _selection.Selected[index],
                HorizontalAlignment = HorizontalAlignment.Stretch,
                IsTextSearchEnabled = true,
                Margin = new Avalonia.Thickness(0, 0, 8, 0)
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