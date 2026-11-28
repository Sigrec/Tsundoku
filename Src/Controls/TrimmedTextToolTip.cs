using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Tsundoku.Controls;

/// <summary>
/// Lets a <see cref="TextBlock"/>'s tooltip open only when its text is cut off (shown with an
/// ellipsis), so hovering a title that fits doesn't repeat it. Set the tooltip as usual, then
/// <c>controls:TrimmedTextToolTip.OnlyWhenTrimmed="True"</c>.
/// </summary>
public static class TrimmedTextToolTip
{
    public static readonly AttachedProperty<bool> OnlyWhenTrimmedProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, bool>("OnlyWhenTrimmed", typeof(TrimmedTextToolTip));

    static TrimmedTextToolTip() =>
        OnlyWhenTrimmedProperty.Changed.AddClassHandler<TextBlock>((textBlock, e) =>
        {
            if (e.NewValue is true)
            {
                ToolTip.AddToolTipOpeningHandler(textBlock, OnToolTipOpening);
            }
            else
            {
                ToolTip.RemoveToolTipOpeningHandler(textBlock, OnToolTipOpening);
            }
        });

    public static bool GetOnlyWhenTrimmed(TextBlock textBlock) => textBlock.GetValue(OnlyWhenTrimmedProperty);

    public static void SetOnlyWhenTrimmed(TextBlock textBlock, bool value) => textBlock.SetValue(OnlyWhenTrimmedProperty, value);

    /// <summary>Whether <paramref name="textBlock"/> is currently showing its text cut off.</summary>
    public static bool IsTrimmed(TextBlock textBlock) =>
        textBlock.TextLayout.TextLines.Any(line => line.HasCollapsed);

    private static void OnToolTipOpening(object? sender, CancelRoutedEventArgs e)
    {
        if (sender is TextBlock textBlock && !IsTrimmed(textBlock))
        {
            e.Cancel = true;
        }
    }
}
