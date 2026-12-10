using System.Windows;
using System.Windows.Media;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Publishes immutable semantic text brushes as dynamic WPF resources.</summary>
public static class ReadingPresentation
{
    /// <summary>Applies a validated palette without changing application backgrounds or log data.</summary>
    /// <param name="resources">The application resource dictionary used by reading views.</param>
    /// <param name="palette">The resolved semantic colors to publish.</param>
    public static void Apply(ResourceDictionary resources, ReadingPalette palette)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(palette);
        foreach (ReadingColorRole role in Enum.GetValues<ReadingColorRole>())
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(palette.ColorFor(role)));
            brush.Freeze();
            resources[$"Reading{role}Brush"] = brush;
        }
    }
}
