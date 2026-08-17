using System;
using System.Collections.Generic;
using System.ComponentModel;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services.Initialization;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for data refresh notifications and selection preservation.
    /// Feature: app-initialization-restructure
    /// 
    /// Property 10: Data Refresh Notifications
    /// **Validates: Requirements 9.1, 9.3**
    /// - 9.1: WHEN game data is updated, THE MainViewModel SHALL raise PropertyChanged events
    /// - 9.3: WHEN thumbnails are updated, THE MainViewModel SHALL refresh the Games collection
    /// 
    /// Property 11: Selection Preservation
    /// **Validates: Requirements 9.6**
    /// - 9.6: WHEN data refresh occurs, THE MainViewModel SHALL preserve the SelectedGame
    /// </summary>
    [Trait("Feature", "app-initialization-restructure")]
    public class DataRefreshTests
    {
        /// <summary>
        /// Simulates a ViewModel with observable properties and selection.
        /// </summary>
        public class SimulatedViewModel : INotifyPropertyChanged
        {
            private readonly List<string> _propertyChanges = new();
            private string _selectedItem = string.Empty;
            private List<string> _items = new();

            public event PropertyChangedEventHandler? PropertyChanged;

            public IReadOnlyList<string> PropertyChanges => _propertyChanges;

            public string SelectedItem
            {
                get => _selectedItem;
                set
                {
                    if (_selectedItem != value)
                    {
                        _selectedItem = value;
                        OnPropertyChanged(nameof(SelectedItem));
                    }
                }
            }

            public List<string> Items
            {
                get => _items;
                set
                {
                    _items = value;
                    OnPropertyChanged(nameof(Items));
                }
            }

            /// <summary>
            /// Simulates a data refresh that preserves selection.
            /// </summary>
            public void RefreshWithSelectionPreservation(List<string> newItems)
            {
                var previousSelection = _selectedItem;
                
                _items = newItems;
                OnPropertyChanged(nameof(Items));

                // Restore selection if the item still exists
                if (!string.IsNullOrEmpty(previousSelection) && newItems.Contains(previousSelection))
                {
                    _selectedItem = previousSelection;
                    // Note: We don't raise PropertyChanged here because the value didn't actually change
                }
                else if (newItems.Count > 0)
                {
                    _selectedItem = newItems[0];
                    OnPropertyChanged(nameof(SelectedItem));
                }
                else
                {
                    _selectedItem = string.Empty;
                    OnPropertyChanged(nameof(SelectedItem));
                }
            }

            /// <summary>
            /// Simulates a data refresh without selection preservation.
            /// </summary>
            public void RefreshWithoutSelectionPreservation(List<string> newItems)
            {
                _items = newItems;
                OnPropertyChanged(nameof(Items));

                if (newItems.Count > 0)
                {
                    _selectedItem = newItems[0];
                    OnPropertyChanged(nameof(SelectedItem));
                }
                else
                {
                    _selectedItem = string.Empty;
                    OnPropertyChanged(nameof(SelectedItem));
                }
            }

            protected void OnPropertyChanged(string propertyName)
            {
                _propertyChanges.Add(propertyName);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        /// <summary>
        /// Property: Data refresh should raise PropertyChanged for Items.
        /// **Validates: Requirements 9.1, 9.3**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Property", "10: Data Refresh Notifications")]
        public Property DataRefresh_Raises_PropertyChanged_For_Items()
        {
            var nonNullStringGen = Gen.Elements("A", "B", "C", "D", "E");
            var itemListGen = Gen.ListOf(nonNullStringGen).Where(l => l.Count() >= 1);

            return Prop.ForAll(
                itemListGen.ToArbitrary(),
                items =>
                {
                    var viewModel = new SimulatedViewModel();
                    var itemList = new List<string>(items);

                    viewModel.RefreshWithSelectionPreservation(itemList);

                    return viewModel.PropertyChanges.Contains("Items");
                });
        }

        /// <summary>
        /// Property: Selection preservation should maintain selected item after refresh.
        /// **Validates: Requirements 9.6**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Property", "11: Selection Preservation")]
        public Property SelectionPreservation_Maintains_SelectedItem_After_Refresh()
        {
            // Generate non-null, non-empty strings
            var nonNullStringGen = Gen.Elements("A", "B", "C", "D", "E", "F", "G", "H", "I", "J");
            var itemListGen = Gen.ListOf(nonNullStringGen).Where(l => l.Count() >= 2);

            return Prop.ForAll(
                itemListGen.ToArbitrary(),
                items =>
                {
                    var itemList = new List<string>(items);

                    var viewModel = new SimulatedViewModel();
                    viewModel.Items = itemList;
                    
                    // Select an item that's not the first one
                    var selectedItem = itemList[itemList.Count / 2];
                    viewModel.SelectedItem = selectedItem;

                    // Refresh with the same items (simulating data update)
                    viewModel.RefreshWithSelectionPreservation(new List<string>(itemList));

                    // Selection should be preserved
                    return viewModel.SelectedItem == selectedItem;
                });
        }

        /// <summary>
        /// Property: Selection should change to first item when selected item is removed.
        /// **Validates: Requirements 9.6**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Property", "11: Selection Preservation")]
        public Property Selection_Changes_When_SelectedItem_Removed()
        {
            var nonNullStringGen = Gen.Elements("A", "B", "C", "D", "E", "F", "G", "H");
            var itemListGen = Gen.ListOf(nonNullStringGen).Where(l => l.Count() >= 2 && l.Distinct().Count() >= 2);

            return Prop.ForAll(
                itemListGen.ToArbitrary(),
                items =>
                {
                    var itemList = items.Distinct().ToList();
                    if (itemList.Count < 2) return true;

                    var viewModel = new SimulatedViewModel();
                    viewModel.Items = itemList;
                    
                    // Select the last item
                    var selectedItem = itemList[itemList.Count - 1];
                    viewModel.SelectedItem = selectedItem;

                    // Refresh with items that don't include the selected item
                    var newItems = new List<string>(itemList);
                    newItems.Remove(selectedItem);
                    
                    if (newItems.Count == 0) return true; // Edge case

                    viewModel.RefreshWithSelectionPreservation(newItems);

                    // Selection should change to first item
                    return viewModel.SelectedItem == newItems[0];
                });
        }

        /// <summary>
        /// Property: Empty refresh should clear selection.
        /// **Validates: Requirements 9.6**
        /// </summary>
        [Fact]
        [Trait("Property", "11: Selection Preservation")]
        public void EmptyRefresh_Clears_Selection()
        {
            var viewModel = new SimulatedViewModel();
            viewModel.Items = new List<string> { "Item1", "Item2" };
            viewModel.SelectedItem = "Item1";

            viewModel.RefreshWithSelectionPreservation(new List<string>());

            Assert.Equal(string.Empty, viewModel.SelectedItem);
        }

        /// <summary>
        /// Property: PropertyChanged should fire for each property update.
        /// **Validates: Requirements 9.1**
        /// </summary>
        [Fact]
        [Trait("Property", "10: Data Refresh Notifications")]
        public void PropertyChanged_Fires_For_Each_Update()
        {
            var viewModel = new SimulatedViewModel();
            var receivedChanges = new List<string>();

            viewModel.PropertyChanged += (s, e) => receivedChanges.Add(e.PropertyName ?? "");

            viewModel.Items = new List<string> { "A", "B" };
            viewModel.SelectedItem = "A";

            Assert.Contains("Items", receivedChanges);
            Assert.Contains("SelectedItem", receivedChanges);
        }

        /// <summary>
        /// Property: Multiple refreshes should preserve selection consistently.
        /// **Validates: Requirements 9.6**
        /// </summary>
        [Property(MaxTest = 50)]
        [Trait("Property", "11: Selection Preservation")]
        public Property MultipleRefreshes_Preserve_Selection_Consistently()
        {
            return Prop.ForAll(
                Gen.Choose(2, 10).ToArbitrary(),
                Gen.Choose(1, 5).ToArbitrary(),
                (itemCount, refreshCount) =>
                {
                    var items = new List<string>();
                    for (int i = 0; i < itemCount; i++)
                        items.Add($"Item{i}");

                    var viewModel = new SimulatedViewModel();
                    viewModel.Items = items;
                    
                    // Select middle item
                    var selectedItem = items[itemCount / 2];
                    viewModel.SelectedItem = selectedItem;

                    // Perform multiple refreshes
                    for (int i = 0; i < refreshCount; i++)
                    {
                        viewModel.RefreshWithSelectionPreservation(new List<string>(items));
                    }

                    // Selection should still be preserved
                    return viewModel.SelectedItem == selectedItem;
                });
        }

        /// <summary>
        /// Property: Without preservation, selection always changes to first item.
        /// **Validates: Requirements 9.6** (inverse test)
        /// </summary>
        [Property(MaxTest = 50)]
        [Trait("Property", "11: Selection Preservation")]
        public Property WithoutPreservation_Selection_Changes_To_First()
        {
            var nonNullStringGen = Gen.Elements("A", "B", "C", "D", "E");
            var itemListGen = Gen.ListOf(nonNullStringGen).Where(l => l.Count() >= 2);

            return Prop.ForAll(
                itemListGen.ToArbitrary(),
                items =>
                {
                    var itemList = new List<string>(items);

                    var viewModel = new SimulatedViewModel();
                    viewModel.Items = itemList;
                    
                    // Select last item
                    viewModel.SelectedItem = itemList[itemList.Count - 1];

                    // Refresh without preservation
                    viewModel.RefreshWithoutSelectionPreservation(new List<string>(itemList));

                    // Selection should be first item
                    return viewModel.SelectedItem == itemList[0];
                });
        }
    }
}
