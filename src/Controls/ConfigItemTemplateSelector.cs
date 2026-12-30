#nullable enable
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Controls
{
    /// <summary>
    /// Selects between the category header template and setting row template for the
    /// virtualized flat configuration list.
    /// </summary>
    public sealed class ConfigItemTemplateSelector : DataTemplateSelector
    {
        public DataTemplate? CategoryTemplate { get; set; }
        public DataTemplate? SettingTemplate { get; set; }

        protected override DataTemplate? SelectTemplateCore(object item)
        {
            return item is ConfigCategoryGroup ? CategoryTemplate : SettingTemplate;
        }

        protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container)
        {
            return SelectTemplateCore(item);
        }
    }
}
