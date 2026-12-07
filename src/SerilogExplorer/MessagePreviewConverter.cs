using System.Globalization;
using System.Windows.Data;

namespace SerilogExplorer;

public sealed class MessagePreviewConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string text = value as string ?? "";
        int newline = text.AsSpan().IndexOfAny('\r', '\n');
        return (newline < 0 ? text : text[..newline]).TrimEnd();
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
