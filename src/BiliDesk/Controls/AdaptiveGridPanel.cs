using System.Windows;
using System.Windows.Controls;

namespace BiliDesk.Controls;

/// <summary>
/// Responsive multi-column grid that stretches every card evenly across the full viewport width
/// with zero uneven right-edge whitespace.
/// </summary>
public sealed class AdaptiveGridPanel : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty =
        DependencyProperty.Register(nameof(MinItemWidth), typeof(double), typeof(AdaptiveGridPanel),
            new FrameworkPropertyMetadata(260.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty HorizontalGapProperty =
        DependencyProperty.Register(nameof(HorizontalGap), typeof(double), typeof(AdaptiveGridPanel),
            new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty VerticalGapProperty =
        DependencyProperty.Register(nameof(VerticalGap), typeof(double), typeof(AdaptiveGridPanel),
            new FrameworkPropertyMetadata(18.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinItemWidth
    {
        get => (double)GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    public double HorizontalGap
    {
        get => (double)GetValue(HorizontalGapProperty);
        set => SetValue(HorizontalGapProperty, value);
    }

    public double VerticalGap
    {
        get => (double)GetValue(VerticalGapProperty);
        set => SetValue(VerticalGapProperty, value);
    }

    private int ComputeColumns(double availableWidth)
    {
        if (double.IsInfinity(availableWidth) || availableWidth <= 0) return 4;
        var minW = Math.Max(120, MinItemWidth);
        var gap = Math.Max(0, HorizontalGap);
        return Math.Max(1, (int)Math.Floor((availableWidth + gap) / (minW + gap)));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        int count = InternalChildren.Count;
        if (count == 0) return new Size(0, 0);

        double width = double.IsInfinity(availableSize.Width) ? 1080 : availableSize.Width;
        int cols = ComputeColumns(width);
        double gapX = Math.Max(0, HorizontalGap);
        double gapY = Math.Max(0, VerticalGap);
        double itemWidth = Math.Max(120, (width - (cols - 1) * gapX) / cols);

        double totalHeight = 0;
        double currentRowHeight = 0;

        for (int i = 0; i < count; i++)
        {
            var child = InternalChildren[i];
            child.Measure(new Size(itemWidth, double.PositiveInfinity));
            currentRowHeight = Math.Max(currentRowHeight, child.DesiredSize.Height);

            bool endOfRow = ((i + 1) % cols == 0) || (i == count - 1);
            if (endOfRow)
            {
                totalHeight += currentRowHeight;
                if (i < count - 1) totalHeight += gapY;
                currentRowHeight = 0;
            }
        }

        return new Size(width, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int count = InternalChildren.Count;
        if (count == 0) return finalSize;

        int cols = ComputeColumns(finalSize.Width);
        double gapX = Math.Max(0, HorizontalGap);
        double gapY = Math.Max(0, VerticalGap);
        double itemWidth = Math.Max(120, (finalSize.Width - (cols - 1) * gapX) / cols);

        double y = 0;
        int rowStart = 0;

        while (rowStart < count)
        {
            int rowEnd = Math.Min(count, rowStart + cols);
            double rowHeight = 0;
            for (int i = rowStart; i < rowEnd; i++)
            {
                rowHeight = Math.Max(rowHeight, InternalChildren[i].DesiredSize.Height);
            }

            for (int i = rowStart; i < rowEnd; i++)
            {
                int col = i - rowStart;
                double x = col * (itemWidth + gapX);
                InternalChildren[i].Arrange(new Rect(x, y, itemWidth, rowHeight));
            }

            y += rowHeight + gapY;
            rowStart = rowEnd;
        }

        return finalSize;
    }
}
