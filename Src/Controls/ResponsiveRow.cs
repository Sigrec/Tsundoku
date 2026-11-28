using Avalonia.Controls;

namespace Tsundoku.Controls;

/// <summary>
/// Lays out two children, a left group and a right group, on one line with the right group pushed to
/// the right edge, as long as they fit with at least <see cref="MinGap"/> between them. When the space
/// is narrower than that, the right group wraps onto its own line under the left one. Children that
/// are <see cref="WrapPanel"/>s also wrap their own items when a single line is too narrow for them.
/// </summary>
public sealed class ResponsiveRow : Panel
{
    public static readonly StyledProperty<double> MinGapProperty =
        AvaloniaProperty.Register<ResponsiveRow, double>(nameof(MinGap), 16);

    public static readonly StyledProperty<double> LineSpacingProperty =
        AvaloniaProperty.Register<ResponsiveRow, double>(nameof(LineSpacing), 8);

    private bool _wrapped;

    static ResponsiveRow() => AffectsMeasure<ResponsiveRow>(MinGapProperty, LineSpacingProperty);

    /// <summary>The smallest gap allowed between the two groups before the right one wraps.</summary>
    public double MinGap
    {
        get => GetValue(MinGapProperty);
        set => SetValue(MinGapProperty, value);
    }

    /// <summary>Vertical space between the two groups once wrapped.</summary>
    public double LineSpacing
    {
        get => GetValue(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    /// <summary>Whether the right group is currently on its own line.</summary>
    public bool IsWrapped => _wrapped;

    protected override Size MeasureOverride(Size availableSize)
    {
        (Control? left, Control? right) = GetGroups();
        if (left is null) return default;

        Size unbounded = new(double.PositiveInfinity, availableSize.Height);
        left.Measure(unbounded);
        if (right is null)
        {
            left.Measure(availableSize);
            return left.DesiredSize;
        }
        right.Measure(unbounded);

        double oneLineWidth = left.DesiredSize.Width + MinGap + right.DesiredSize.Width;
        _wrapped = oneLineWidth > availableSize.Width;
        if (!_wrapped)
        {
            double width = double.IsInfinity(availableSize.Width) ? oneLineWidth : availableSize.Width;
            return new Size(width, Math.Max(left.DesiredSize.Height, right.DesiredSize.Height));
        }

        Size lineSize = new(availableSize.Width, double.PositiveInfinity);
        left.Measure(lineSize);
        right.Measure(lineSize);
        return new Size(
            Math.Min(availableSize.Width, Math.Max(left.DesiredSize.Width, right.DesiredSize.Width)),
            left.DesiredSize.Height + LineSpacing + right.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        (Control? left, Control? right) = GetGroups();
        if (left is null) return finalSize;
        if (right is null)
        {
            left.Arrange(new Rect(finalSize));
            return finalSize;
        }

        if (!_wrapped)
        {
            double height = finalSize.Height;
            left.Arrange(new Rect(0, (height - left.DesiredSize.Height) / 2, left.DesiredSize.Width, left.DesiredSize.Height));
            right.Arrange(new Rect(finalSize.Width - right.DesiredSize.Width, (height - right.DesiredSize.Height) / 2, right.DesiredSize.Width, right.DesiredSize.Height));
        }
        else
        {
            left.Arrange(new Rect(0, 0, Math.Min(left.DesiredSize.Width, finalSize.Width), left.DesiredSize.Height));
            right.Arrange(new Rect(0, left.DesiredSize.Height + LineSpacing, Math.Min(right.DesiredSize.Width, finalSize.Width), right.DesiredSize.Height));
        }
        return finalSize;
    }

    private (Control? Left, Control? Right) GetGroups()
    {
        List<Control> visible = [.. Children.Where(child => child.IsVisible)];
        return (visible.ElementAtOrDefault(0), visible.ElementAtOrDefault(1));
    }
}
