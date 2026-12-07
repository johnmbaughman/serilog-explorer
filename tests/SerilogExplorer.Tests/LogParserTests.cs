using Serilog.Events;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests plain-text entry recognition, source preservation, and diagnostics.</summary>
public sealed class LogParserTests
{
    /// <summary>Verifies: recognizes exact template and all levels.</summary>
    /// <param name="level">The rendered full level name in the input header.</param>
    /// <param name="expected">The expected parsed Serilog severity.</param>
    [Theory]
    [InlineData("Verbose", LogEventLevel.Verbose)]
    [InlineData("Debug", LogEventLevel.Debug)]
    [InlineData("Information", LogEventLevel.Information)]
    [InlineData("Warning", LogEventLevel.Warning)]
    [InlineData("Error", LogEventLevel.Error)]
    [InlineData("Fatal", LogEventLevel.Fatal)]
    public void RecognizesExactTemplateAndAllLevels(string level, LogEventLevel expected)
    {
        string text = $"[2026/12/02 01:02:03 {level}] : Example.Source : Message : with separators ";

        LogParseResult result = new LogParser().Parse(text);

        LogEntry entry = Assert.Single(result.Entries);
        Assert.Equal(new DateTime(2026, 12, 2, 1, 2, 3, DateTimeKind.Unspecified), entry.Timestamp);
        Assert.Equal(DateTimeKind.Unspecified, entry.Timestamp.Kind);
        Assert.Equal(expected, entry.Level);
        Assert.Equal("Example.Source", entry.SourceContext);
        Assert.Equal("Message : with separators ", entry.Message);
        Assert.Equal(text, entry.RawText);
        Assert.Equal(1, entry.StartLine);
        Assert.Equal(1, entry.EndLine);
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.UnrecognizedText);
    }

    /// <summary>Verifies: preserves multiline text whitespace and source locations.</summary>
    /// <param name="newline">The source line-ending sequence to preserve exactly.</param>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void PreservesMultilineTextWhitespaceAndSourceLocations(string newline)
    {
        string first = "[2026/12/02 01:02:03 Error] :  : Multiline 日本語 🐛 " + newline
            + " second line  " + newline + "System.Exception: boom" + newline + "   at Example.Method()" + newline + newline;
        string second = "[2026/12/01 23:59:59 Debug] : Other : Last entry";
        string text = first + second;

        LogParseResult result = new LogParser().Parse(text);

        Assert.Equal(2, result.Entries.Length);
        Assert.Equal(first, result.Entries[0].RawText);
        Assert.Equal("", result.Entries[0].SourceContext);
        Assert.Equal("Multiline 日本語 🐛 " + newline + " second line  " + newline
            + "System.Exception: boom" + newline + "   at Example.Method()" + newline + newline, result.Entries[0].Message);
        Assert.Equal((1, 5), (result.Entries[0].StartLine, result.Entries[0].EndLine));
        Assert.Equal((6, 6), (result.Entries[1].StartLine, result.Entries[1].EndLine));
        Assert.Equal(second, result.Entries[1].RawText);
        Assert.Equal(text, string.Concat(result.Entries.Select(entry => entry.RawText)));
        Assert.Equal(text, result.OriginalText);
        Assert.Empty(result.Diagnostics);
    }

    /// <summary>Verifies: malformed header is retained and subsequent valid entry still parses.</summary>
    /// <param name="malformed">The header-like input that must be retained with a warning.</param>
    [Theory]
    [InlineData("[2026/02/30 01:02:03 Error] : Source : Invalid date")]
    [InlineData("[2026/12/02 25:02:03 Error] : Source : Invalid hour")]
    [InlineData("[2026/12/02 01:02:03 ERR] : Source : Abbreviated level")]
    [InlineData("[2026/12/02 01:02:03 error] : Source : Wrong case")]
    [InlineData("[2026/12/02 01:02:03 4] : Source : Numeric level")]
    [InlineData("[2026/12/02 01:02:03 Error]: Source : Missing spaces")]
    [InlineData("[2026/12/02 01:02:03 Error] : Missing source separator")]
    [InlineData("[2026-12-02 01:02:03 Error] : Source : Wrong timestamp format")]
    public void MalformedHeaderIsRetainedAndSubsequentValidEntryStillParses(string malformed)
    {
        const string valid = "[2026/12/02 01:02:03 Information] : Source : Valid";
        string text = valid + "\n" + malformed + "\n" + valid;

        LogParseResult result = new LogParser().Parse(text);

        Assert.Equal(2, result.Entries.Length);
        Assert.Equal(valid + "\n" + malformed + "\n", result.Entries[0].RawText);
        Assert.Equal((1, 2), (result.Entries[0].StartLine, result.Entries[0].EndLine));
        Assert.Equal(3, result.Entries[1].StartLine);
        LogDiagnostic warning = Assert.Single(result.Diagnostics);
        Assert.Equal(LogDiagnosticKind.MalformedHeader, warning.Kind);
        Assert.Equal(2, warning.StartLine);
        Assert.Equal(2, warning.EndLine);
        Assert.Equal(text, string.Concat(result.Entries.Select(entry => entry.RawText)));
    }

    /// <summary>Verifies: retains leading and wholly unrecognized content.</summary>
    [Fact]
    public void RetainsLeadingAndWhollyUnrecognizedContent()
    {
        const string prefix = "Unexpected content\r\n[2026/broken]\n\n";
        const string valid = "[2026/12/02 01:02:03 Information] : Source : Valid\n";

        LogParseResult result = new LogParser().Parse(prefix + valid);

        Assert.Equal(prefix, result.UnrecognizedText);
        Assert.Equal((4, 4), (Assert.Single(result.Entries).StartLine, result.Entries[0].EndLine));
        Assert.Contains(result.Diagnostics, warning => warning.Kind == LogDiagnosticKind.UnrecognizedContent
            && warning.StartLine == 1 && warning.EndLine == 3);
        Assert.Contains(result.Diagnostics, warning => warning.Kind == LogDiagnosticKind.MalformedHeader && warning.StartLine == 2);
        Assert.Equal(prefix + valid, result.UnrecognizedText + string.Concat(result.Entries.Select(entry => entry.RawText)));

        LogParseResult unrecognized = new LogParser().Parse(prefix);
        Assert.Empty(unrecognized.Entries);
        Assert.Equal(prefix, unrecognized.UnrecognizedText);
        Assert.Equal(prefix, unrecognized.OriginalText);
        Assert.Contains(unrecognized.Diagnostics, warning => warning.Kind == LogDiagnosticKind.UnrecognizedContent && warning.EndLine == 3);
    }

    /// <summary>Verifies: empty input is a valid empty result.</summary>
    [Fact]
    public void EmptyInputIsAValidEmptyResult()
    {
        LogParseResult result = new LogParser().Parse("");
        Assert.Empty(result.Entries);
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.UnrecognizedText);
        Assert.Empty(result.OriginalText);
    }

    /// <summary>Verifies: valid header in multiline text starts another entry as documented.</summary>
    [Fact]
    public void ValidHeaderInMultilineTextStartsAnotherEntryAsDocumented()
    {
        const string header = "[2026/12/02 01:02:03 Debug] : Source : Header-shaped content";
        Assert.Equal(2, new LogParser().Parse(header + "\n" + header).Entries.Length);
    }

    /// <summary>Verifies: timestamp parsing does not depend on current culture.</summary>
    [Fact]
    public void TimestampParsingDoesNotDependOnCurrentCulture()
    {
        System.Globalization.CultureInfo original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("ar-SA");
            LogParseResult result = new LogParser().Parse("[2026/12/02 01:02:03 Debug] : Source : Message");
            Assert.Equal(2026, Assert.Single(result.Entries).Timestamp.Year);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>Verifies: rejects null and honors cancellation.</summary>
    [Fact]
    public void RejectsNullAndHonorsCancellation()
    {
        Assert.Throws<ArgumentNullException>(() => new LogParser().Parse(null!));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => new LogParser().Parse("", cancellation.Token));
    }
}
