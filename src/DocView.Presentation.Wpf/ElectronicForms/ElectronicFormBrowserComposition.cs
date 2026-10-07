using DocView.Infrastructure;

namespace DocView.Presentation.Wpf;

/// <summary>One composition-owned routing snapshot shared by existing electronic surfaces and workflow windows.</summary>
/// <remarks>The optional display constructor remains compatible with the B-owned surface call sites. Only Program
/// initializes this snapshot before creating windows; no Domain/ViewModel or display reads the environment.</remarks>
internal static class ElectronicFormBrowserComposition
{
    private static BrowserCompatibilityConfiguration? configuration;

    internal static BrowserCompatibilityConfiguration? Configuration => Volatile.Read(ref configuration);

    /// <summary>Publishes one immutable process-startup policy; changing engines in an existing view is forbidden.</summary>
    internal static void Initialize(BrowserCompatibilityConfiguration value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (Interlocked.CompareExchange(ref configuration, value, null) is not null)
            throw new InvalidOperationException("Electronic form browser policy is already initialized.");
    }
}
