using System.Globalization;
using Avalonia.Data.Converters;

namespace Tsundoku.Converters;

/// <summary>Shows a series rating like <c>8.5</c>, or a dash when it hasn't been rated (negative).</summary>
public sealed class RatingTextConverter : IValueConverter
{
    public static readonly RatingTextConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is decimal rating && rating >= 0 ? rating.ToString("0.##", culture) : "–";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
