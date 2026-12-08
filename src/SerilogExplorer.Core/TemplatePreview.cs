using System.Diagnostics;
using System.Globalization;
using Serilog.Events;
using Serilog.Formatting.Display;
using Serilog.Parsing;

namespace SerilogExplorer.Core;

/// <summary>Renders a fixed representative event through Serilog without reading or writing log files.</summary>
public static class TemplatePreview
{
    /// <summary>Formats the sample using an already validated output template and invariant culture.</summary>
    /// <param name="template">The compiled definition whose exact output template is rendered.</param>
    /// <returns>Real Serilog output with a multiline message, exception, core properties, and trace identifiers.</returns>
    public static string Render(CompiledLogTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var sample = new LogEvent(new DateTimeOffset(2026, 12, 7, 10, 20, 30, 123, TimeSpan.FromHours(5.5)),
            LogEventLevel.Error, new InvalidOperationException("Sample operation failed."),
            new MessageTemplateParser().Parse("Processing order {OrderId}\nRetry scheduled."),
            [new("OrderId", new ScalarValue(42)), new("SourceContext", new ScalarValue("Example.OrderService")),
             new("Customer", new ScalarValue("Sample customer"))],
            ActivityTraceId.CreateFromString("0123456789abcdef0123456789abcdef"),
            ActivitySpanId.CreateFromString("0123456789abcdef"));
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        new MessageTemplateTextFormatter(template.Definition.Template, CultureInfo.InvariantCulture).Format(sample, output);
        return output.ToString();
    }
}
