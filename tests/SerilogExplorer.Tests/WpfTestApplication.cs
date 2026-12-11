using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using System.Xml.Linq;

namespace SerilogExplorer.Tests;

/// <summary>Loads production XAML resources without running services or accessing the real user profile.</summary>
internal static class WpfTestApplication
{
    /// <summary>Creates the suite's STA application using the embedded copy of the current production resource markup.</summary>
    /// <returns>A WPF application whose startup has no production settings, logging, or window side effects.</returns>
    internal static Application Create()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Assembly.Load("MaterialDesignThemes.Wpf");
        Assembly.Load("MaterialDesignColors");
        using Stream stream = typeof(WpfTestApplication).Assembly.GetManifestResourceStream("SerilogExplorer.Tests.AppResources.xaml")
            ?? throw new InvalidDataException("The production resource fixture is missing.");
        XDocument source = XDocument.Load(stream);
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var markup = new XElement(source.Root!.Element(presentation + "Application.Resources")!.Elements().Single());
        foreach (XAttribute declaration in source.Root.Attributes().Where(attribute => attribute.IsNamespaceDeclaration))
        {
            markup.SetAttributeValue(declaration.Name, declaration.Value);
        }
        app.Resources = (ResourceDictionary)XamlReader.Parse(markup.ToString());
        return app;
    }
}
