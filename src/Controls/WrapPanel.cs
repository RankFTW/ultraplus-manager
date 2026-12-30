#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace UltraPlusModManager.Controls
{
    /// <summary>
    /// Lightweight horizontal wrapping panel replacing CommunityToolkit's WrapPanel.
    /// Respects HorizontalAlignment (Left, Center, Right) per wrapped row.
    /// </summary>
    public sealed class WrapPanel : Panel
    {
        // WinUI stores Size as 32-bit float and applies UseLayoutRounding at fractional DPI scales,
        // so ArrangeOverride can receive a finalSize.Width slightly smaller (up to 0.5 DIPs) than
        // the unrounded 64-bit sum of children's DesiredSize.Width computed in MeasureOverride.
        private const double LayoutTolerance = 0.5;

        public static readonly DependencyProperty HorizontalSpacingProperty =
            DependencyProperty.Register(nameof(HorizontalSpacing), typeof(double), typeof(WrapPanel),
                new PropertyMetadata(0.0, OnLayoutPropertyChanged));

        public static readonly DependencyProperty VerticalSpacingProperty =
            DependencyProperty.Register(nameof(VerticalSpacing), typeof(double), typeof(WrapPanel),
                new PropertyMetadata(0.0, OnLayoutPropertyChanged));

        public double HorizontalSpacing
        {
            get => (double)GetValue(HorizontalSpacingProperty);
            set => SetValue(HorizontalSpacingProperty, value);
        }

        public double VerticalSpacing
        {
            get => (double)GetValue(VerticalSpacingProperty);
            set => SetValue(VerticalSpacingProperty, value);
        }

        private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is WrapPanel panel) panel.InvalidateMeasure();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var maxWidth = double.IsInfinity(availableSize.Width) ? double.MaxValue : availableSize.Width;
            var childConstraint = new Size(availableSize.Width, double.PositiveInfinity);
            var hSpacing = HorizontalSpacing;
            var vSpacing = VerticalSpacing;

            double currentRowWidth = 0;
            double currentRowHeight = 0;
            double totalWidth = 0;
            double totalHeight = 0;
            int visibleInRow = 0;

            foreach (var child in Children)
            {
                child.Measure(childConstraint);
                if (child.Visibility == Visibility.Collapsed)
                    continue;

                var desired = child.DesiredSize;
                var spacing = visibleInRow > 0 ? hSpacing : 0;

                if (visibleInRow > 0 && currentRowWidth + spacing + desired.Width > maxWidth + LayoutTolerance)
                {
                    totalWidth = Math.Max(totalWidth, currentRowWidth);
                    totalHeight += currentRowHeight + vSpacing;
                    currentRowWidth = desired.Width;
                    currentRowHeight = desired.Height;
                    visibleInRow = 1;
                }
                else
                {
                    currentRowWidth += spacing + desired.Width;
                    currentRowHeight = Math.Max(currentRowHeight, desired.Height);
                    visibleInRow++;
                }
            }

            if (visibleInRow > 0)
            {
                totalWidth = Math.Max(totalWidth, currentRowWidth);
                totalHeight += currentRowHeight;
            }

            var measuredWidth = totalWidth > 0 ? Math.Ceiling(totalWidth - 1e-4) : 0;
            var measuredHeight = totalHeight > 0 ? Math.Ceiling(totalHeight - 1e-4) : 0;

            return new Size(
                Math.Min(measuredWidth, availableSize.Width),
                Math.Min(measuredHeight, availableSize.Height));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var maxWidth = finalSize.Width;
            var hSpacing = HorizontalSpacing;
            var vSpacing = VerticalSpacing;

            var row = new List<UIElement>();
            double rowWidth = 0;
            double rowHeight = 0;
            double y = 0;

            void ArrangeRow()
            {
                if (row.Count == 0) return;

                double x = HorizontalAlignment switch
                {
                    HorizontalAlignment.Right => Math.Max(0, maxWidth - rowWidth),
                    HorizontalAlignment.Center => Math.Max(0, (maxWidth - rowWidth) / 2.0),
                    _ => 0
                };

                foreach (var item in row)
                {
                    var desired = item.DesiredSize;
                    item.Arrange(new Rect(x, y, desired.Width, rowHeight));
                    x += desired.Width + hSpacing;
                }

                y += rowHeight + vSpacing;
                row.Clear();
                rowWidth = 0;
                rowHeight = 0;
            }

            foreach (var child in Children)
            {
                if (child.Visibility == Visibility.Collapsed)
                    continue;

                var desired = child.DesiredSize;
                var spacing = row.Count > 0 ? hSpacing : 0;

                if (row.Count > 0 && rowWidth + spacing + desired.Width > maxWidth + LayoutTolerance)
                {
                    ArrangeRow();
                }

                if (row.Count > 0) rowWidth += hSpacing;
                row.Add(child);
                rowWidth += desired.Width;
                rowHeight = Math.Max(rowHeight, desired.Height);
            }

            ArrangeRow();
            return finalSize;
        }
    }
}
