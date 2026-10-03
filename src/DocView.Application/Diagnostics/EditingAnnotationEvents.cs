using Microsoft.Extensions.Logging;

namespace DocView.Application.Diagnostics;

/// <summary>Typed safe events for lazy annotation inspection; content, filenames and author labels are deliberately absent.</summary>
/// <remarks>Infrastructure calls these through the common compliance-enabled logger. Operation scope supplies
/// correlation and numeric page identity. All values are bounded metadata/fixed outcome codes; no native object
/// or arbitrary exception message is destructured before file, console or mail publication.</remarks>
public static partial class EditingAnnotationEvents
{
    /// <summary>Records retained layer count and degraded opaque capability without exposing annotation contents.</summary>
    [LoggerMessage(2200, LogLevel.Debug, "Annotation inspection retained {Count} layers; opaque {Enabled}")]
    public static partial void Inspected(ILogger logger, int count, bool enabled);

    /// <summary>Records the owned inspection's terminal outcome/time; outcome comes only from reviewed fixed codes.</summary>
    [LoggerMessage(2201, LogLevel.Information, "Annotation inspection ended {Outcome} in {ElapsedMs} ms")]
    public static partial void Ended(ILogger logger, string outcome, long elapsedMs);
}
