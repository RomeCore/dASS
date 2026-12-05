using System.Globalization;
using Avalonia.Data.Converters;

namespace LLMDesktopAssistant.Converters;

/// <summary>
/// Converts a value by comparing its text form to the converter parameter.
/// Returns true if the text equals the parameter (case-insensitive by default).
/// </summary>
/// <remarks>
/// The value does not have to be a string: an enum is compared by its name, which is what lets a style class be
/// bound to an enum member (for example a chip severity).
/// </remarks>
public class StringEqualsConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var text = value?.ToString();
        var expected = parameter?.ToString();

        return text is not null && expected is not null
            && string.Equals(text, expected, StringComparison.OrdinalIgnoreCase);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
