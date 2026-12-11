using System.Text.Json.Serialization;

namespace SerilogExplorer.Core;

/// <summary>Specifies the remembered application appearance independently of reading color overrides.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AppearanceMode>))]
public enum AppearanceMode
{
    /// <summary>Uses light backgrounds, including for settings written before appearance modes existed.</summary>
    Light,
    /// <summary>Uses dark backgrounds and their corresponding default semantic text colors.</summary>
    Dark,
    /// <summary>Follows the Windows application appearance, falling back to Light if unavailable.</summary>
    System
}
