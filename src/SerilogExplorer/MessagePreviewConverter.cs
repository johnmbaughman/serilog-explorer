using System.Globalization;
using System.Windows.Data;

namespace SerilogExplorer;

/// <summary>Produces a trimmed first-line message preview for the entry grid.</summary>
public sealed class MessagePreviewConverter : IValueConverter
{
    /// <summary>Returns the first line of a message with trailing whitespace removed.</summary>
    /// <param name="value">The message string; a non-string input is treated as empty.</param>
    /// <param name="targetType">The binding target type; unused for the text preview.</param>
    /// <param name="parameter">The binding parameter; unused.</param>
    /// <param name="culture">The binding culture; the preview is culture-independent.</param>
    /// <returns>The single-line preview string.</returns>
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string text = value as string ?? "";
        int newline = text.AsSpan().IndexOfAny('\r', '\n');
        return (newline < 0 ? text : text[..newline]).TrimEnd();
    }

    /// <summary>Rejects updates from the read-only preview binding.</summary>
    /// <param name="value">The proposed target value.</param>
    /// <param name="targetType">The source type requested by the binding.</param>
    /// <param name="parameter">The binding parameter.</param>
    /// <param name="culture">The binding culture.</param>
    /// <exception cref="NotSupportedException">Preview text cannot be converted back into an entry message.</exception>
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
