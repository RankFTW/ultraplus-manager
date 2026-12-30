#nullable enable
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;

namespace UltraPlusModManager.ViewModels
{
    /// <summary>
    /// Shared row presentation metrics attached to each ConfigSetting and ConfigCategoryGroup so
    /// virtualized item templates bind directly without ElementName visual-tree walks.
    /// </summary>
    public sealed class ConfigRowLayoutState : INotifyPropertyChanged
    {
        private bool _isCompact;
        private bool _hideDescriptions;
        private double _appFontSize = 14;

        public Thickness SettingMargin => _isCompact
            ? new Thickness(0, 0, 0, 4)
            : new Thickness(0, 0, 0, 6);

        public Thickness SettingPadding => _isCompact
            ? new Thickness(18, 4, 12, 4)
            : new Thickness(18, 10, 12, 10);

        public Thickness CategoryMargin => _isCompact
            ? new Thickness(0, 12, 0, 4)
            : new Thickness(0, 15, 0, 8);

        public Visibility DescriptionVisibility => _hideDescriptions
            ? Visibility.Collapsed
            : Visibility.Visible;

        public TextWrapping DescriptionWrapping => _isCompact
            ? TextWrapping.NoWrap
            : TextWrapping.Wrap;

        public int DescriptionMaxLines => _isCompact ? 1 : 3;

        public double DescriptionOpacity => _isCompact ? 0.8 : 0.7;

        public double DescriptionFontSize
        {
            get
            {
                var scale = _appFontSize / 14.0;
                return (_isCompact ? 12.0 : 11.0) * scale;
            }
        }

        public void Update(bool isCompact, bool hideDescriptions, double appFontSize)
        {
            var compactChanged = _isCompact != isCompact;
            var hideChanged = _hideDescriptions != hideDescriptions;
            var fontChanged = _appFontSize != appFontSize;

            if (!compactChanged && !hideChanged && !fontChanged)
                return;

            _isCompact = isCompact;
            _hideDescriptions = hideDescriptions;
            _appFontSize = appFontSize > 0 ? appFontSize : 14;

            if (compactChanged)
            {
                OnPropertyChanged(nameof(SettingMargin));
                OnPropertyChanged(nameof(SettingPadding));
                OnPropertyChanged(nameof(CategoryMargin));
                OnPropertyChanged(nameof(DescriptionWrapping));
                OnPropertyChanged(nameof(DescriptionMaxLines));
                OnPropertyChanged(nameof(DescriptionOpacity));
                OnPropertyChanged(nameof(DescriptionFontSize));
            }
            if (hideChanged)
            {
                OnPropertyChanged(nameof(DescriptionVisibility));
            }
            if (fontChanged && !compactChanged)
            {
                OnPropertyChanged(nameof(DescriptionFontSize));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
