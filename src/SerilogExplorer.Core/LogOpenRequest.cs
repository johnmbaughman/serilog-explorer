namespace SerilogExplorer.Core;

/// <summary>A selected path and immutable validated definition for one file read.</summary>
/// <param name="FilePath">The selected log path; loading resolves its absolute identity.</param>
/// <param name="Template">The compiled definition actually used for the read.</param>
/// <param name="IsTemporary">Whether the user explicitly chose a built-in definition while settings were unavailable.</param>
public sealed record LogOpenRequest(string FilePath, CompiledLogTemplate Template, bool IsTemporary = false);
