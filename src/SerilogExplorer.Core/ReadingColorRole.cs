namespace SerilogExplorer.Core;

/// <summary>Identifies semantic text colors in log reading views.</summary>
public enum ReadingColorRole
{
    /// <summary>Verbose severity text.</summary>
    Verbose,
    /// <summary>Debug severity text.</summary>
    Debug,
    /// <summary>Information severity text.</summary>
    Information,
    /// <summary>Warning severity text.</summary>
    Warning,
    /// <summary>Error severity text.</summary>
    Error,
    /// <summary>Fatal severity text.</summary>
    Fatal,
    /// <summary>Exception headings and inner-exception boundaries.</summary>
    Exception,
    /// <summary>Recognizable application stack frames.</summary>
    ApplicationFrame,
    /// <summary>Recognizable framework stack frames.</summary>
    FrameworkFrame,
    /// <summary>Captured source file and line references.</summary>
    SourceLocation
}
