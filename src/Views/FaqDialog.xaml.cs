using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Frequently-asked-questions dialog. Entries are sourced from <see cref="FaqService"/>, which
    /// reads the updatable faq.json (local cache) or the embedded fallback, and are rendered as
    /// expandable items.
    /// </summary>
    public sealed partial class FaqDialog : ContentDialog
    {
        public FaqDialog()
        {
            this.InitializeComponent();
            PopulateEntries();
        }

        private void PopulateEntries()
        {
            var entries = new FaqService().GetEntries();
            var isFirst = true;
            var scale = (App.SharedViewModel?.AppFontSize ?? 14) / 14.0;

            foreach (var entry in entries)
            {
                var header = new TextBlock
                {
                    Text = entry.Question,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    FontSize = 16 * scale,
                    TextWrapping = TextWrapping.Wrap
                };

                var answer = new TextBlock
                {
                    Text = entry.Answer,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 15 * scale,
                    LineHeight = 22 * scale,
                    Opacity = 0.85
                };

                var expander = new Expander
                {
                    Header = header,
                    Content = answer,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    IsExpanded = isFirst
                };

                FaqItemsPanel.Children.Add(expander);
                isFirst = false;
            }
        }
    }
}
