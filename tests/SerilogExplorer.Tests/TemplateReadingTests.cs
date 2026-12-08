using System.Diagnostics;
using System.Globalization;
using System.IO;
using Serilog.Events;
using Serilog.Formatting.Display;
using Serilog.Parsing;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Verifies template readers against real Serilog output and preserves failure boundaries.</summary>
public sealed class TemplateReadingTests
{
    private const string Header = "{Timestamp:yyyy/MM/dd HH:mm:ss} | {Level} | ";

    /// <summary>Checks both exact seeded templates against Serilog's formatter for every severity.</summary>
    /// <param name="templateIndex">The seeded layout to render and read.</param>
    /// <param name="level">The event severity to render.</param>
    [Theory]
    [InlineData(0, LogEventLevel.Verbose)]
    [InlineData(0, LogEventLevel.Debug)]
    [InlineData(0, LogEventLevel.Information)]
    [InlineData(0, LogEventLevel.Warning)]
    [InlineData(0, LogEventLevel.Error)]
    [InlineData(0, LogEventLevel.Fatal)]
    [InlineData(1, LogEventLevel.Verbose)]
    [InlineData(1, LogEventLevel.Debug)]
    [InlineData(1, LogEventLevel.Information)]
    [InlineData(1, LogEventLevel.Warning)]
    [InlineData(1, LogEventLevel.Error)]
    [InlineData(1, LogEventLevel.Fatal)]
    public void DefaultsReadActualFormatterOutput(int templateIndex, LogEventLevel level)
    {
        LogTemplate definition = ViewerSettings.Defaults.Templates[templateIndex];
        string text = Render(definition, level);
        LogParseResult parsed = new LogParser(CompiledLogTemplate.Compile(definition)).Parse("prefix\r\n" + text + text);
        Assert.Equal(2, parsed.Entries.Length);
        LogEntry entry = parsed.Entries[0];
        Assert.Equal(level, entry.Level);
        Assert.Equal(text, entry.RawText);
        Assert.Contains("hello 日本語\nsecond line", entry.Message);
        Assert.Contains("System.InvalidOperationException: example failure", entry.Message);
        Assert.Equal(DateTimeKind.Unspecified, entry.Timestamp.Kind);
        Assert.Equal(new DateTime(2026, 12, 7, 10, 20, 30).AddMilliseconds(templateIndex == 0 ? 123 : 0), entry.Timestamp);
        Assert.Equal(templateIndex == 0 ? TimeSpan.FromHours(5.5) : (TimeSpan?)null, entry.TimestampOffset);
        Assert.Equal(templateIndex == 0 ? "2026-12-07 10:20:30.123 +05:30" : "2026/12/07 10:20:30", entry.TimestampText);
        Assert.Equal(templateIndex == 0 ? "" : "Example.Source", entry.SourceContext);
        Assert.Equal("prefix\r\n", parsed.UnrecognizedText);
        Assert.Equal(2, entry.StartLine);
        Assert.Equal(entry.EndLine + 1, parsed.Entries[1].StartLine);
        Assert.Equal(LogDiagnosticKind.UnrecognizedContent, Assert.Single(parsed.Diagnostics).Kind);
    }

    /// <summary>Checks escaped literals, empty core values, properties data, and tracing fields.</summary>
    /// <param name="includeValues">Whether optional source and tracing values are present.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OptionalCoreFieldsPreserveRenderedValues(bool includeValues)
    {
        var definition = new LogTemplate("Core fields", "{{start}} " + Header
            + "{SourceContext} | {TraceId} | {SpanId} | {Properties:j} | {Message:lj}{NewLine}{Exception}");
        string text = Render(definition, LogEventLevel.Information, includeValues);
        LogEntry entry = Assert.Single(new LogParser(CompiledLogTemplate.Compile(definition)).Parse(text).Entries);
        Assert.Equal(text, entry.RawText);
        Assert.Equal(includeValues ? "Example.Source" : "", entry.SourceContext);
        Assert.Equal(includeValues ? "0123456789abcdef0123456789abcdef" : "", entry.RenderedFields["TraceId"]);
        Assert.Equal(includeValues ? "0123456789abcdef" : "", entry.RenderedFields["SpanId"]);
        Assert.Contains("CustomField", entry.RenderedFields["Properties"]);
        Assert.Contains("{Unknown}", entry.RenderedFields["Properties"]);
        Assert.StartsWith("hello", entry.Message);
    }

    /// <summary>Rejects renderable but unsupported or ambiguous layouts before use.</summary>
    /// <param name="text">The invalid layout to compile.</param>
    [Theory]
    [InlineData("")]
    [InlineData("{Message:lj}")]
    [InlineData(Header + "{Message:lj}")]
    [InlineData("{Timestamp:yyyy/MM/dd HH:mm:ss} | {Message:lj}{NewLine}")]
    [InlineData(Header + "{Message}")]
    [InlineData(Header + "{Message:lj}{Custom}")]
    [InlineData(Header + "{Message:lj}{Level}")]
    [InlineData(Header + "{SourceContext}{Properties}{Message:lj}")]
    [InlineData(Header + "{Message:lj}{SourceContext}")]
    [InlineData(Header + "{Message:lj}{Exception}")]
    [InlineData(Header + "{Message:lj}{NewLine}{Exception}{Exception}")]
    [InlineData(Header + "{NewLine}{Message:lj}")]
    [InlineData(Header + "{SourceContext,10} | {Message:lj}")]
    [InlineData(Header + "{@SourceContext} | {Message:lj}")]
    [InlineData(Header + "{Properties:x} | {Message:lj}")]
    [InlineData(Header + "{Message:lj}{NewLine:x}")]
    [InlineData(Header + "{Message:lj}{")]
    [InlineData(Header + "{Message:lj}}")]
    [InlineData(Header + "{Message:lj}{bad name}")]
    [InlineData(Header + "{Message:lj}{nested{bad}")]
    [InlineData("{Timestamp:O} | {Level} | {Message:lj}")]
    [InlineData("{Timestamp:yyyy/MM/dd HH:mm:ss} | {Level:w3} | {Message:lj}")]
    [InlineData("{Level} | {Timestamp:yyyy/MM/dd HH:mm:ss} | {Message:lj}")]
    [InlineData("{Timestamp:yyyy/MM/dd HH:mm:ss}\n{Level} | {Message:lj}")]
    public void InvalidLayoutsAreRejected(string text)
        => Assert.Throws<InvalidDataException>(() => CompiledLogTemplate.Compile(new("Invalid", text)));

    /// <summary>Reports runtime reader limits as validation errors rather than unexpected startup failures.</summary>
    [Fact]
    public void OversizedHeaderProducesValidationError()
        => Assert.Throws<InvalidDataException>(() => CompiledLogTemplate.Compile(
            new("Oversized", new string('x', 10000) + Header + "{Message:lj}{NewLine}")));

    /// <summary>Reads empty messages and optional exception-free entries with literal or component newlines.</summary>
    /// <param name="ending">The entry separator in the template.</param>
    [Theory]
    [InlineData("{NewLine}")]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData("\r")]
    public void EmptyMessagesAndLiteralLineEndingsAreSupported(string ending)
    {
        var definition = new LogTemplate("Minimal", Header + "{Message:lj}" + ending);
        string newline = ending == "{NewLine}" ? Environment.NewLine : ending;
        string line = "2026/12/07 10:20:30 | Information | ";
        LogParseResult result = new LogParser(CompiledLogTemplate.Compile(definition)).Parse(line + newline + line);
        Assert.Equal(2, result.Entries.Length);
        Assert.Equal(newline, result.Entries[0].Message);
        Assert.Equal("", result.Entries[1].Message);
        Assert.Empty(result.Diagnostics);
    }

    /// <summary>Reads offset timestamps independently of the machine's current culture.</summary>
    [Fact]
    public void OffsetTimestampParsingIsCultureIndependent()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new("ar-SA");
            LogTemplate definition = ViewerSettings.Defaults.Templates[0];
            LogEntry entry = Assert.Single(new LogParser(CompiledLogTemplate.Compile(definition))
                .Parse(Render(definition, LogEventLevel.Warning)).Entries);
            Assert.Equal(TimeSpan.FromHours(5.5), entry.TimestampOffset);
            Assert.Equal(123, entry.Timestamp.Millisecond);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>Retains invalid dates, offsets, and severities while recovering at a valid header.</summary>
    /// <param name="header">The malformed first-line prefix.</param>
    [Theory]
    [InlineData("2026-02-30 10:20:30.123 +05:30 [INF] ")]
    [InlineData("2026-12-07 10:20:30.123 +15:00 [INF] ")]
    [InlineData("2026-12-07 10:20:30.123 +05:30 [Information] ")]
    [InlineData("2026-12-07 10:20:30.123 +05:30 [BAD] ")]
    [InlineData("2026-12-07 10:20:30.1234 +05:30 [INF] ")]
    public void MalformedDefaultHeadersAreRetained(string header)
    {
        LogTemplate definition = ViewerSettings.Defaults.Templates[0];
        var parser = new LogParser(CompiledLogTemplate.Compile(definition));
        string valid = Render(definition, LogEventLevel.Information);
        LogParseResult result = parser.Parse(header + "bad\r\n" + valid + header + "retained\n");
        Assert.Equal(header + "bad\r\n", result.UnrecognizedText);
        Assert.EndsWith(header + "retained\n", Assert.Single(result.Entries).Message);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Kind == LogDiagnosticKind.MalformedHeader));
        Assert.Equal(result.OriginalText, result.UnrecognizedText + string.Concat(result.Entries.Select(e => e.RawText)));
    }

    /// <summary>Filters fractions and offsets by exact wall-clock bounds without rounding or UTC conversion.</summary>
    /// <param name="bound">An equivalent supported input spelling.</param>
    [Theory]
    [InlineData("2026/12/07 10:20:30.123")]
    [InlineData("2026-12-07 10:20:30.123 -08:00")]
    [InlineData("2026-12-07 10:20:30.1230000 +05:30")]
    public void FractionalBoundsAreExactWallClockTimes(string bound)
    {
        LogTemplate definition = ViewerSettings.Defaults.Templates[0];
        LogParseResult parsed = new LogParser(CompiledLogTemplate.Compile(definition))
            .Parse(Render(definition, LogEventLevel.Information));
        Assert.True(LogFilter.TryCreate([LogEventLevel.Information], bound, bound, "", out var filter, out _));
        Assert.Single(filter!.Apply(parsed.Entries));
        Assert.True(LogFilter.TryCreate([LogEventLevel.Information], "", "2026/12/07 10:20:30", "", out filter, out _));
        Assert.Empty(filter!.Apply(parsed.Entries));
        Assert.True(LogFilter.TryCreate([LogEventLevel.Information], "2026/12/07 10:20:30.1230001", "", "", out filter, out _));
        Assert.Empty(filter!.Apply(parsed.Entries));
    }

    /// <summary>Checks selected-template snapshots, read failures, retry, and retained definition identity.</summary>
    [Fact]
    public async Task SelectedSnapshotRecordsDefinitionAndSupportsRetry()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".log");
        LogTemplate definition = ViewerSettings.Defaults.Templates[0];
        CompiledLogTemplate compiled = CompiledLogTemplate.Compile(definition);
        var loader = new LogSnapshotLoader();
        try
        {
            await File.WriteAllTextAsync(path, Render(definition, LogEventLevel.Error));
            LogSnapshot snapshot = await loader.LoadAsync(path, compiled);
            Assert.Equal(definition, snapshot.Template);
            Assert.Single(snapshot.Content.Entries);
            Assert.Empty((await loader.LoadAsync(path)).Content.Entries);
            File.Delete(path);
            await Assert.ThrowsAsync<LogFileLoadException>(() => loader.LoadAsync(path, compiled));
            Assert.Equal(definition, snapshot.Template);
            Assert.Single(snapshot.Content.Entries);
            await File.WriteAllTextAsync(path, Render(definition, LogEventLevel.Debug));
            Assert.Equal(LogEventLevel.Debug, Assert.Single((await loader.LoadAsync(path, compiled)).Content.Entries).Level);
            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAsync(path, compiled, canceled.Token));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Ensures invalid saved definitions and edits preserve existing settings bytes.</summary>
    [Fact]
    public void CatalogRequiresReadableTemplatesWithoutResettingData()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        try
        {
            var store = new ViewerSettingsStore(path);
            LogTemplate original = store.LoadOrCreate().Templates[0];
            byte[] before = File.ReadAllBytes(path);
            Assert.Throws<InvalidDataException>(() => store.AddTemplate(new("Bad", "{Message}")));
            Assert.Throws<InvalidDataException>(() => store.UpdateTemplate(original, original with { Template = "{Message}" }));
            Assert.Equal(before, File.ReadAllBytes(path));
            var node = System.Text.Json.Nodes.JsonNode.Parse(before)!;
            node["templates"]![0]!["template"] = "{Message}";
            File.WriteAllText(path, node.ToJsonString());
            byte[] invalid = File.ReadAllBytes(path);
            Assert.Throws<InvalidDataException>(() => store.LoadOrCreate());
            Assert.Equal(invalid, File.ReadAllBytes(path));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static string Render(LogTemplate definition, LogEventLevel level, bool includeValues = true)
    {
        var properties = new List<LogEventProperty> { new("CustomField", new ScalarValue("{Unknown}")) };
        if (includeValues)
        {
            properties.Add(new("SourceContext", new ScalarValue("Example.Source")));
        }
        var logEvent = new LogEvent(new DateTimeOffset(2026, 12, 7, 10, 20, 30, 123, TimeSpan.FromHours(5.5)),
            level, new InvalidOperationException("example failure"), new MessageTemplateParser().Parse("hello 日本語\nsecond line"),
            properties, includeValues ? ActivityTraceId.CreateFromString("0123456789abcdef0123456789abcdef") : default,
            includeValues ? ActivitySpanId.CreateFromString("0123456789abcdef") : default);
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        new MessageTemplateTextFormatter(definition.Template, CultureInfo.InvariantCulture).Format(logEvent, output);
        return output.ToString();
    }
}
