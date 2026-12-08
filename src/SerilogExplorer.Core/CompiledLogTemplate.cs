using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Serilog.Events;
using Serilog.Parsing;

namespace SerilogExplorer.Core;

/// <summary>A validated, immutable description of a readable Serilog first-line header.</summary>
public sealed class CompiledLogTemplate
{
    private readonly Regex _header;
    private readonly string _timestampFormat;
    private readonly bool _abbreviatedLevel;
    private readonly string _prefix;
    private readonly ImmutableArray<string> _fields;

    private CompiledLogTemplate(LogTemplate definition, Regex header, string timestampFormat,
        bool abbreviatedLevel, string prefix, ImmutableArray<string> fields)
    {
        Definition = definition;
        _header = header;
        _timestampFormat = timestampFormat;
        _abbreviatedLevel = abbreviatedLevel;
        _prefix = prefix;
        _fields = fields;
    }

    /// <summary>Gets the exact named definition used to compile this reader.</summary>
    public LogTemplate Definition { get; }

    /// <summary>Validates syntax, core components, modifiers, and identifiable first-line field boundaries.</summary>
    /// <param name="definition">The selected template; its text is never normalized.</param>
    /// <returns>A reusable reader for the supported layout.</returns>
    /// <exception cref="InvalidDataException">The layout cannot be read reliably by the supported reader.</exception>
    public static CompiledLogTemplate Compile(LogTemplate definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(definition.Template);
        List<MessageTemplateToken> tokens = Tokenize(definition.Template);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var fields = ImmutableArray.CreateBuilder<string>();
        var pattern = new StringBuilder(@"\A");
        string timestampFormat = "";
        string prefix = "";
        bool abbreviated = false;
        bool messageSeen = false;
        bool newlineAfterMessage = false;
        bool previousProperty = false;
        foreach (MessageTemplateToken token in tokens)
        {
            if (token is TextToken literal)
            {
                if (!messageSeen)
                {
                    if (literal.Text.Contains('\r') || literal.Text.Contains('\n'))
                    {
                        throw Invalid("The complete header through Message must be on the first line.");
                    }
                    pattern.Append(Regex.Escape(literal.Text));
                    if (names.Count == 0)
                    {
                        prefix += literal.Text;
                    }
                }
                else if (literal.Text.Contains('\r') || literal.Text.Contains('\n'))
                {
                    newlineAfterMessage = true;
                }
                // Once Message starts, all literal and continuation text remains in Message/RawText.
                previousProperty = literal.Text.Length == 0 && previousProperty;
                continue;
            }
            var property = (PropertyToken)token;
            string name = property.PropertyName;
            if (property.Alignment is not null || property.Destructuring != Destructuring.Default)
            {
                throw Invalid("Alignment and destructuring modifiers are not supported.");
            }
            if (name != "NewLine" && !names.Add(name))
            {
                throw Invalid($"Duplicate component {name}.");
            }
            string expression = name switch
            {
                "Timestamp" when property.Format is "yyyy/MM/dd HH:mm:ss" or "yyyy-MM-dd HH:mm:ss.fff zzz"
                    => property.Format == "yyyy/MM/dd HH:mm:ss"
                        ? @"[0-9]{4}/[0-9]{2}/[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}"
                        : @"[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}\.[0-9]{3} [+-][0-9]{2}:[0-9]{2}",
                "Level" when property.Format is null or "u3" => property.Format == "u3"
                    ? "VRB|DBG|INF|WRN|ERR|FTL" : "Verbose|Debug|Information|Warning|Error|Fatal",
                "Message" when property.Format == "lj" => "",
                "SourceContext" when property.Format is null => @"[^\r\n]*?",
                "Properties" when property.Format is null or "j" => @"[^\r\n]*?",
                "TraceId" when property.Format is null => "(?:[0-9a-f]{32})?",
                "SpanId" when property.Format is null => "(?:[0-9a-f]{16})?",
                "NewLine" or "Exception" when property.Format is null => "",
                _ => throw Invalid($"Unsupported component or format: {property}.")
            };
            if (messageSeen)
            {
                if (name == "NewLine")
                {
                    newlineAfterMessage = true;
                }
                else if (name != "Exception" || !newlineAfterMessage)
                {
                    throw Invalid("Only NewLine and an Exception after NewLine may follow Message.");
                }
                continue;
            }
            if (name is "NewLine" or "Exception")
            {
                throw Invalid("NewLine and Exception must follow Message.");
            }
            if (previousProperty)
            {
                throw Invalid("Header components require a nonempty literal separator.");
            }
            if (names.Count == 1 && name != "Timestamp")
            {
                throw Invalid("Timestamp must be the first header component.");
            }
            if (name == "Timestamp")
            {
                timestampFormat = property.Format!;
            }
            if (name == "Level")
            {
                abbreviated = property.Format == "u3";
            }
            if (name == "Message")
            {
                messageSeen = true;
            }
            else
            {
                pattern.Append("(?<").Append(name).Append('>').Append(expression).Append(')');
                fields.Add(name);
            }
            previousProperty = true;
        }
        if (!names.Contains("Timestamp") || !names.Contains("Level") || !messageSeen)
        {
            throw Invalid("One Timestamp, Level, and Message:lj are required in the first-line header.");
        }
        if (!newlineAfterMessage)
        {
            throw Invalid("A NewLine component or literal line ending must terminate each entry.");
        }
        try
        {
            return new(definition, new Regex(pattern.ToString(), RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking,
                TimeSpan.FromSeconds(1)), timestampFormat, abbreviated, prefix, fields.ToImmutable());
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException("The output template exceeds the supported header reader's complexity.", exception);
        }
    }

    /// <summary>Recognizes a header and captures wall-clock time, offset, and optional rendered fields.</summary>
    /// <param name="line">One source line without its line ending.</param>
    /// <param name="header">The captured header when recognition succeeds.</param>
    /// <returns>True only for a complete, valid header matching this layout.</returns>
    internal bool TryReadHeader(string line, out TemplateHeader header)
    {
        header = default;
        Match match = _header.Match(line);
        if (!match.Success)
        {
            return false;
        }
        string renderedTimestamp = match.Groups["Timestamp"].Value;
        DateTime timestamp;
        TimeSpan? offset = null;
        if (_timestampFormat.EndsWith("zzz", StringComparison.Ordinal))
        {
            if (!DateTimeOffset.TryParseExact(renderedTimestamp, _timestampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsed))
            {
                return false;
            }
            timestamp = parsed.DateTime;
            offset = parsed.Offset;
        }
        else if (!DateTime.TryParseExact(renderedTimestamp, _timestampFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out timestamp))
        {
            return false;
        }
        string levelText = match.Groups["Level"].Value;
        LogEventLevel level = _abbreviatedLevel ? levelText switch
        {
            "VRB" => LogEventLevel.Verbose,
            "DBG" => LogEventLevel.Debug,
            "INF" => LogEventLevel.Information,
            "WRN" => LogEventLevel.Warning,
            "ERR" => LogEventLevel.Error,
            _ => LogEventLevel.Fatal
        } : Enum.Parse<LogEventLevel>(levelText);
        ImmutableDictionary<string, string> values = _fields.Where(name => name is not "Timestamp" and not "Level")
            .ToImmutableDictionary(name => name, name => match.Groups[name].Value);
        header = new(timestamp, offset, renderedTimestamp, level, values, match.Length);
        return true;
    }

    /// <summary>Identifies timestamp-shaped lines for retained malformed-header diagnostics.</summary>
    /// <param name="line">The source line to examine.</param>
    /// <returns>True when the literal prefix is followed by an ASCII digit.</returns>
    internal bool LooksLikeHeader(string line) => line.StartsWith(_prefix, StringComparison.Ordinal)
        && line.Length > _prefix.Length && char.IsAsciiDigit(line[_prefix.Length]);

    private static List<MessageTemplateToken> Tokenize(string text)
    {
        // Serilog deliberately treats malformed placeholders as literal text. The editor/reader must reject them.
        for (int index = 0; index < text.Length; index++)
        {
            char current = text[index];
            if (current is not ('{' or '}'))
            {
                continue;
            }
            if (index + 1 < text.Length && text[index + 1] == current)
            {
                index++;
                continue;
            }
            if (current == '}')
            {
                throw Invalid("Unescaped closing brace.");
            }
            int end = text.IndexOf('}', index + 1);
            if (end < 0 || text.AsSpan(index + 1, end - index - 1).Contains('{'))
            {
                throw Invalid("Unclosed or nested placeholder.");
            }
            MessageTemplateToken[] parsed = new MessageTemplateParser().Parse(text[index..(end + 1)]).Tokens.ToArray();
            if (parsed.Length != 1 || parsed[0] is not PropertyToken)
            {
                throw Invalid("Malformed placeholder.");
            }
            index = end;
        }
        return new MessageTemplateParser().Parse(text).Tokens.ToList();
    }

    private static InvalidDataException Invalid(string reason) => new($"Unreadable output template: {reason}");
}

/// <summary>Captures a recognized first-line header without changing rendered values.</summary>
/// <param name="Timestamp">The timezone-unspecified wall-clock time.</param>
/// <param name="Offset">The explicit offset, or null when none was rendered.</param>
/// <param name="TimestampText">The exact rendered timestamp.</param>
/// <param name="Level">The recognized severity.</param>
/// <param name="Fields">Optional rendered core header fields.</param>
/// <param name="MessageOffset">The message's character offset on the source line.</param>
internal readonly record struct TemplateHeader(DateTime Timestamp, TimeSpan? Offset, string TimestampText,
    LogEventLevel Level, ImmutableDictionary<string, string> Fields, int MessageOffset);
