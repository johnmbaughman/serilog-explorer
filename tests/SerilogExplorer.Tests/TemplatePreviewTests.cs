using System.Globalization;
using Serilog.Events;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Verifies sample rendering and the supported component insertion contract.</summary>
public sealed class TemplatePreviewTests
{
    /// <summary>The sample is deterministic, culture independent, and readable using both seeded definitions.</summary>
    /// <param name="index">The seeded definition whose real formatter output is tested.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void SampleUsesActualSerilogRendering(int index)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new("ar-SA");
            CompiledLogTemplate compiled = CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[index]);
            string sample = TemplatePreview.Render(compiled);
            string expectedHeader = index == 0 ? "2026-12-07 10:20:30.123 +05:30 [ERR] "
                : "[2026/12/07 10:20:30 Error] : Example.OrderService : ";
            string expected = expectedHeader + "Processing order 42\nRetry scheduled." + (index == 0 ? "" : " ")
                + Environment.NewLine + "System.InvalidOperationException: Sample operation failed." + Environment.NewLine
                + (index == 0 ? "" : Environment.NewLine);
            Assert.Equal(expected, sample);
            Assert.Equal(sample, TemplatePreview.Render(compiled));
            LogEntry entry = Assert.Single(new LogParser(compiled).Parse(sample).Entries);
            Assert.Equal(LogEventLevel.Error, entry.Level);
            Assert.Contains("Processing order 42\nRetry scheduled.", entry.Message);
            Assert.Contains("System.InvalidOperationException: Sample operation failed.", entry.Message);
            Assert.Equal(index == 0 ? "2026-12-07 10:20:30.123 +05:30" : "2026/12/07 10:20:30", entry.TimestampText);
            Assert.Equal(index == 0 ? "" : "Example.OrderService", entry.SourceContext);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>All offered component variants are accepted and rendered by the same reader/formatter contract.</summary>
    [Fact]
    public void InsertionVariantsAgreeWithTheCompilerAndFormatter()
    {
        Assert.Equal(12, TemplateComponent.Supported.Length);
        foreach (TemplateComponent component in TemplateComponent.Supported)
        {
            string text = component.Token.StartsWith("{Timestamp", StringComparison.Ordinal)
                ? component.Token + " | {Level} | {Message:lj}{NewLine}"
                : component.Token.StartsWith("{Level", StringComparison.Ordinal)
                    ? "{Timestamp:yyyy/MM/dd HH:mm:ss} | " + component.Token + " | {Message:lj}{NewLine}"
                    : component.Token is "{Message:lj}" or "{NewLine}" or "{Exception}"
                        ? ViewerSettings.Defaults.Templates[0].Template
                        : "{Timestamp:yyyy/MM/dd HH:mm:ss} | {Level} | " + component.Token + " | {Message:lj}{NewLine}";
            CompiledLogTemplate compiled = CompiledLogTemplate.Compile(new("Variant", text));
            LogEntry entry = Assert.Single(new LogParser(compiled).Parse(TemplatePreview.Render(compiled)).Entries);
            Assert.NotEmpty(component.Description);
            if (component.Token == "{TraceId}")
            {
                Assert.Equal("0123456789abcdef0123456789abcdef", entry.RenderedFields["TraceId"]);
            }
            if (component.Token == "{Properties:j}")
            {
                Assert.Contains("Sample customer", entry.RenderedFields["Properties"]);
            }
        }
    }

}
