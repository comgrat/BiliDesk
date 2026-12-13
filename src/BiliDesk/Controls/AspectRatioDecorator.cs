using System.Windows;
using System.Windows.Controls;

namespace BiliDesk.Controls;

/// <summary>
/// Maintains a locked width-to-height aspect ratio (default 16:9) for responsive video thumbnails and stages.
/// Set StretchToFill=True to bypass aspect locking (e.g. fullscreen, mini-player, and 320x180 floating previews).
/// </summary>
public sealed class AspectRatioDecorator : Decorator
{
    public static readonly DependencyProperty AspectRatioProperty =
        DependencyProperty.Register(nameof(AspectRatio), typeof(double), typeof(AspectRatioDecorator),
            new FrameworkPropertyMetadata(16.0 / 9.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty StretchToFillProperty =
        DependencyProperty.Register(nameof(StretchToFill), typeof(bool), typeof(AspectRatioDecorator),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double AspectRatio
    {
        get => (double)GetValue(AspectRatioProperty);
        set => SetValue(AspectRatioProperty, value);
    }

    public bool StretchToFill
    {
        get => (bool)GetValue(StretchToFillProperty);
        set => SetValue(StretchToFillProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (StretchToFill)
        {
            double fillW = double.IsInfinity(constraint.Width) ? 320 : constraint.Width;
            double fillH = double.IsInfinity(constraint.Height) ? fillW / (AspectRatio > 0 ? AspectRatio : 16.0 / 9.0) : constraint.Height;
            Child?.Measure(new Size(fillW, fillH));
            return new Size(fillW, fillH);
        }

        double ratio = AspectRatio > 0 ? AspectRatio : 16.0 / 9.0;
        double width = double.IsInfinity(constraint.Width) ? 280 : constraint.Width;
        double height = width / ratio;
        if (!double.IsInfinity(constraint.Height) && height > constraint.Height)
        {
            height = constraint.Height;
        }

        Child?.Measure(new Size(width, height));
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Child?.Arrange(new Rect(0, 0, arrangeSize.Width, arrangeSize.Height));
        return arrangeSize;
    }
}
