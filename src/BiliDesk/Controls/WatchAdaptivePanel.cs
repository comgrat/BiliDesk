using System.Windows;
using System.Windows.Controls;

namespace BiliDesk.Controls;

public enum WatchLayoutRegion
{
    Stage,
    Bottom,
    Side
}

/// <summary>
/// Adaptive watch-page layout panel:
/// - In normal landscape mode, reserves minimum widths/heights for Side and Bottom, fits Stage strictly to the
///   real video aspect ratio with zero letterboxing, and lets whichever non-clamped pane expand to claim leftover space.
/// - For portrait videos (aspect ratio below PortraitThreshold) on wide viewports, switches to a 3-column layout:
///   Left (Bottom content) | Center (full-height portrait video) | Right (Side content).
/// - In chrome-hidden modes (fullscreen, mini-player, 320x180 preview), expands Stage edge-to-edge without reparenting.
/// </summary>
public sealed class WatchAdaptivePanel : Panel
{
    public static readonly DependencyProperty RegionProperty =
        DependencyProperty.RegisterAttached(
            "Region",
            typeof(WatchLayoutRegion),
            typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(WatchLayoutRegion.Stage, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static WatchLayoutRegion GetRegion(DependencyObject element) => (WatchLayoutRegion)element.GetValue(RegionProperty);
    public static void SetRegion(DependencyObject element, WatchLayoutRegion value) => element.SetValue(RegionProperty, value);

    public static readonly DependencyProperty VideoAspectRatioProperty =
        DependencyProperty.Register(nameof(VideoAspectRatio), typeof(double), typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(16.0 / 9.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty IsChromeHiddenProperty =
        DependencyProperty.Register(nameof(IsChromeHidden), typeof(bool), typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty IsSideVisibleProperty =
        DependencyProperty.Register(nameof(IsSideVisible), typeof(bool), typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty SideMinWidthProperty =
        DependencyProperty.Register(nameof(SideMinWidth), typeof(double), typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(340.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty BottomMinHeightProperty =
        DependencyProperty.Register(nameof(BottomMinHeight), typeof(double), typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(176.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty PortraitThresholdProperty =
        DependencyProperty.Register(nameof(PortraitThreshold), typeof(double), typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(0.85, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty PortraitMinTotalWidthProperty =
        DependencyProperty.Register(nameof(PortraitMinTotalWidth), typeof(double), typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(900.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty PortraitLeftMinWidthProperty =
        DependencyProperty.Register(nameof(PortraitLeftMinWidth), typeof(double), typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(300.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    private static readonly DependencyPropertyKey IsPortraitLayoutPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(IsPortraitLayout), typeof(bool), typeof(WatchAdaptivePanel),
            new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty IsPortraitLayoutProperty = IsPortraitLayoutPropertyKey.DependencyProperty;

    public double VideoAspectRatio
    {
        get => (double)GetValue(VideoAspectRatioProperty);
        set => SetValue(VideoAspectRatioProperty, value);
    }

    public bool IsChromeHidden
    {
        get => (bool)GetValue(IsChromeHiddenProperty);
        set => SetValue(IsChromeHiddenProperty, value);
    }

    public bool IsSideVisible
    {
        get => (bool)GetValue(IsSideVisibleProperty);
        set => SetValue(IsSideVisibleProperty, value);
    }

    public double SideMinWidth
    {
        get => (double)GetValue(SideMinWidthProperty);
        set => SetValue(SideMinWidthProperty, value);
    }

    public double BottomMinHeight
    {
        get => (double)GetValue(BottomMinHeightProperty);
        set => SetValue(BottomMinHeightProperty, value);
    }

    public double PortraitThreshold
    {
        get => (double)GetValue(PortraitThresholdProperty);
        set => SetValue(PortraitThresholdProperty, value);
    }

    public double PortraitMinTotalWidth
    {
        get => (double)GetValue(PortraitMinTotalWidthProperty);
        set => SetValue(PortraitMinTotalWidthProperty, value);
    }

    public double PortraitLeftMinWidth
    {
        get => (double)GetValue(PortraitLeftMinWidthProperty);
        set => SetValue(PortraitLeftMinWidthProperty, value);
    }

    public bool IsPortraitLayout
    {
        get => (bool)GetValue(IsPortraitLayoutProperty);
        private set => SetValue(IsPortraitLayoutPropertyKey, value);
    }

    public readonly record struct LayoutRects(Rect Stage, Rect Bottom, Rect Side, bool IsPortrait);

    public LayoutRects ComputeRects(Size available)
    {
        double w = double.IsInfinity(available.Width) || double.IsNaN(available.Width) ? 1140 : Math.Max(0, available.Width);
        double h = double.IsInfinity(available.Height) || double.IsNaN(available.Height) ? 760 : Math.Max(0, available.Height);

        if (IsChromeHidden || w <= 0 || h <= 0)
        {
            return new LayoutRects(new Rect(0, 0, w, h), Rect.Empty, Rect.Empty, false);
        }

        double ratio = VideoAspectRatio is > 0.1 and < 10 ? Math.Clamp(VideoAspectRatio, 0.42, 2.5) : 16.0 / 9.0;
        bool sideOn = IsSideVisible;

        // Portrait 3-column mode: Left (Bottom content) | Center (full-height portrait video) | Right (Side content)
        if (ratio < PortraitThreshold && w >= PortraitMinTotalWidth)
        {
            const double pad = 12;
            double maxStageH = Math.Max(180, h - pad * 2);
            double leftMin = Math.Min(PortraitLeftMinWidth, w * 0.34);
            double rightMin = sideOn ? Math.Min(SideMinWidth, w * 0.36) : 0;
            double maxStageW = Math.Max(180, w - leftMin - rightMin - pad * 2);

            double stageH = maxStageH;
            double stageW = stageH * ratio;
            if (stageW > maxStageW)
            {
                stageW = maxStageW;
                stageH = stageW / ratio;
            }

            double remW = Math.Max(0, w - (stageW + pad * 2));
            double stageY = Math.Max(pad, (h - stageH) / 2.0);

            if (sideOn)
            {
                double extra = Math.Max(0, remW - leftMin - rightMin);
                double leftW = Math.Floor(leftMin + extra * 0.46);
                double rightW = Math.Max(0, Math.Floor(w - leftW - (stageW + pad * 2)));
                double stageX = leftW + pad;
                return new LayoutRects(
                    new Rect(stageX, stageY, stageW, stageH),
                    new Rect(0, 0, leftW, h),
                    new Rect(w - rightW, 0, rightW, h),
                    true);
            }
            else
            {
                double leftW = Math.Floor(Math.Clamp(remW * 0.48, leftMin, Math.Min(remW, 480)));
                double rightArea = Math.Max(stageW, w - leftW);
                double stageX = leftW + Math.Max(pad, (rightArea - stageW) / 2.0);
                return new LayoutRects(
                    new Rect(stageX, stageY, stageW, stageH),
                    new Rect(0, 0, leftW, h),
                    Rect.Empty,
                    true);
            }
        }

        // Standard landscape / square adaptive mode:
        // Fit stage strictly to real video ratio; whichever pane isn't clamped expands to absorb leftover space.
        const double padL = 16;
        const double padR = 14;
        const double padT = 12;
        const double padX = padL + padR;

        if (sideOn)
        {
            double sideMin = Math.Min(SideMinWidth, w * 0.44);
            double bottomMin = Math.Min(BottomMinHeight, h * 0.48);
            double availStageW = Math.Max(180, w - sideMin - padX);
            double availStageH = Math.Max(140, h - bottomMin - padT);

            double stageW;
            double stageH;
            double sideW;

            if (availStageW / availStageH > ratio)
            {
                // Height is the bottleneck (Bottom hit min-height) -> Side expands horizontally to eliminate black bars.
                stageH = availStageH;
                stageW = stageH * ratio;
                sideW = Math.Max(sideMin, w - (stageW + padX));
            }
            else
            {
                // Width is the bottleneck (Side hit min-width) -> Bottom expands vertically to eliminate black bars.
                stageW = availStageW;
                stageH = stageW / ratio;
                sideW = sideMin;
            }

            sideW = Math.Floor(sideW);
            double leftColW = Math.Max(0, w - sideW);
            stageW = Math.Min(stageW, Math.Max(0, leftColW - padX));
            stageH = stageW / ratio;
            double bottomTop = padT + stageH;
            double bottomH = Math.Max(0, h - bottomTop);

            return new LayoutRects(
                new Rect(padL, padT, stageW, stageH),
                new Rect(0, bottomTop, leftColW, bottomH),
                new Rect(leftColW, 0, sideW, h),
                false);
        }
        else
        {
            double bottomMin = Math.Min(BottomMinHeight, h * 0.46);
            double availStageW = Math.Max(180, w - padX);
            double availStageH = Math.Max(140, h - bottomMin - padT);

            double stageW;
            double stageH;
            if (availStageW / availStageH > ratio)
            {
                stageH = availStageH;
                stageW = stageH * ratio;
            }
            else
            {
                stageW = availStageW;
                stageH = stageW / ratio;
            }

            double stageX = Math.Max(padL, (w - stageW) / 2.0);
            double bottomTop = padT + stageH;
            double bottomH = Math.Max(0, h - bottomTop);

            return new LayoutRects(
                new Rect(stageX, padT, stageW, stageH),
                new Rect(0, bottomTop, w, bottomH),
                Rect.Empty,
                false);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var rects = ComputeRects(availableSize);
        if (IsPortraitLayout != rects.IsPortrait)
        {
            IsPortraitLayout = rects.IsPortrait;
        }

        foreach (UIElement child in InternalChildren)
        {
            var region = GetRegion(child);
            var target = region switch
            {
                WatchLayoutRegion.Stage => rects.Stage.Size,
                WatchLayoutRegion.Bottom => rects.Bottom.Size,
                WatchLayoutRegion.Side => rects.Side.Size,
                _ => Size.Empty
            };
            child.Measure(target);
        }

        double desiredW = double.IsInfinity(availableSize.Width) ? 1140 : availableSize.Width;
        double desiredH = double.IsInfinity(availableSize.Height) ? 760 : availableSize.Height;
        return new Size(desiredW, desiredH);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var rects = ComputeRects(finalSize);
        if (IsPortraitLayout != rects.IsPortrait)
        {
            IsPortraitLayout = rects.IsPortrait;
        }

        foreach (UIElement child in InternalChildren)
        {
            var region = GetRegion(child);
            var rect = region switch
            {
                WatchLayoutRegion.Stage => rects.Stage,
                WatchLayoutRegion.Bottom => rects.Bottom,
                WatchLayoutRegion.Side => rects.Side,
                _ => Rect.Empty
            };
            child.Arrange(rect);
        }

        return finalSize;
    }
}
