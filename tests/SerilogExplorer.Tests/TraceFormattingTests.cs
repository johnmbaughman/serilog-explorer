using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests conservative trace classification and lossless source preservation.</summary>
public sealed class TraceFormattingTests
{
    /// <summary>Every source character survives, including mixed line endings, blank lines, and Unicode.</summary>
    /// <param name="text">The original ordinary or malformed trace message.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("plain message 🚀\r\n\n\r ending  ")]
    [InlineData("at broken(\nSystem.Exception: detail\r\n   at Foo.Bar()\n")]
    [InlineData("<script>alert('text')</script>\n{not markup}\t")]
    public void PreservesAllSourceCharacters(string? text)
        => Assert.Equal(text ?? "", string.Concat(TraceFormatting.Format(text).Select(segment => segment.Text)));

    /// <summary>Nested and async traces retain source order while recognizable sections receive distinct roles.</summary>
    [Fact]
    public void RecognizesNestedFramesAndCapturedLocations()
    {
        string text = "Failed request\nSystem.InvalidOperationException: outer\n"
            + " ---> App.CustomException: inner\n   at App.Worker.Run() in C:\\source\\Worker.cs:line 42\n"
            + "   at System.Threading.Tasks.Task.Run()\n   --- End of inner exception stack trace ---\n"
            + "--- End of stack trace from previous location ---\n   at Microsoft.Extensions.Hosting.Host.StartAsync()";
        TraceSegment[] segments = TraceFormatting.Format(text).ToArray();
        Assert.Equal(text, string.Concat(segments.Select(segment => segment.Text)));
        Assert.Null(segments[0].Role);
        Assert.Contains(segments, segment => segment.Text.StartsWith("System.InvalidOperationException", StringComparison.Ordinal)
            && segment.Role == ReadingColorRole.Exception && segment.Bold);
        Assert.Contains(segments, segment => segment.Text.StartsWith(" --->", StringComparison.Ordinal)
            && segment.Role == ReadingColorRole.Exception && segment.Bold);
        Assert.Contains(segments, segment => segment.Text == "   at App.Worker.Run()"
            && segment.Role == ReadingColorRole.ApplicationFrame && segment.Bold);
        Assert.Contains(segments, segment => segment.Text == " in C:\\source\\Worker.cs:line 42"
            && segment.Role == ReadingColorRole.SourceLocation && !segment.Bold);
        Assert.Equal(2, segments.Count(segment => segment.Role == ReadingColorRole.FrameworkFrame && !segment.Bold));
        Assert.Equal(2, segments.Count(segment => segment.Role == ReadingColorRole.Exception && !segment.Bold));
    }

    /// <summary>Unfamiliar or malformed text is not guessed into an exception heading or source location.</summary>
    [Fact]
    public void UnknownTextStaysPlainAndInvalidLocationsRemainInFrame()
    {
        string text = "message contains Exception: not a type\n at incomplete(\nrandom marker ---\n";
        Assert.All(TraceFormatting.Format(text), segment => Assert.Null(segment.Role));
        TraceSegment frame = Assert.Single(TraceFormatting.Format(" at App.Run() in file.cs:line missing"));
        Assert.Equal(ReadingColorRole.ApplicationFrame, frame.Role);
        Assert.Equal(" at App.Run() in file.cs:line missing", frame.Text);
    }
}
