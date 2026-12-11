using System.Windows;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Updates the existing Material theme and captured semantic reading palette together.</summary>
public static class AppearancePresentation
{
    /// <summary>Applies the chosen base appearance without replacing the application's control styles.</summary>
    /// <param name="resources">The application resources receiving semantic reading brushes.</param>
    /// <param name="reading">The startup-captured manual scheme overrides.</param>
    /// <param name="dark">Whether dark backgrounds and defaults should be used.</param>
    public static void Apply(ResourceDictionary resources, ReadingSettings reading, bool dark)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(reading);
        var helper = new PaletteHelper();
        Theme theme = helper.GetTheme();
        theme.SetBaseTheme(dark ? BaseTheme.Dark : BaseTheme.Light);
        theme.SetPrimaryColor(dark ? Color.FromRgb(0x9F, 0xA8, 0xDA) : Color.FromRgb(0x3F, 0x51, 0xB5));
        theme.SetSecondaryColor(dark ? Color.FromRgb(0x80, 0xCB, 0xC4) : Color.FromRgb(0x00, 0x96, 0x88));
        helper.SetTheme(theme);
        ReadingPresentation.Apply(resources, reading.Resolve(dark));
        // Keep severity text readable when Material's normal selected-row fill would brighten a dark row.
        var selection = new SolidColorBrush(dark ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xD9, 0xD9, 0xD9));
        selection.Freeze();
        resources["MaterialDesign.Brush.DataGrid.Selected"] = selection;
    }
}
