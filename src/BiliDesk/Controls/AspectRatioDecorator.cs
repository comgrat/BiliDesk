using System.Windows;
using System.Windows.Controls;

namespace BiliDesk.Controls;

/// <summary>
/// Maintains a locked width-to-height aspect ratio (default 16:9) for responsive video thumbnails.
/// </summary>
public sealed class AspectRatioDecorator : Decorator
{
    public static readonly DependencyProperty AspectRatioProperty =
        DependencyProperty.Register(nameof(AspectRatio), typeof(double), typeof(AspectRatioDecorator),
            new FrameworkPropertyMetadata(16.0 / 9.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double AspectRatio
    {
        get => (double)GetValue(AspectRatioProperty);
        set => SetValue(AspectRatioProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        double ratio = AspectRatio > 0 ? AspectRatio : 16.0 / 9.0;
        double width = double.IsInfinity(constraint.Width) ? 280 : constraint.Width;
        double height = width / ratio;

        Child?.Measure(new Size(width, height));
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Child?.Arrange(new Rect(0, 0, arrangeSize.Width, arrangeSize.Height));
        return arrangeSize;
    }
}
