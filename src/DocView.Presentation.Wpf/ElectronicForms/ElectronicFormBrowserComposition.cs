using DocView.Infrastructure;

namespace DocView.Presentation.Wpf;

/// <summary>Один снимок маршрутизации во владении сборки зависимостей, общий для существующих электронных поверхностей и окон операций.</summary>
/// <remarks>The optional display constructor remains compatible with the B-owned surface call sites. Only Program
/// initializes this snapshot before creating windows; no Domain/ViewModel or display reads the environment.</remarks>
internal static class ElectronicFormBrowserComposition
{
    private static BrowserCompatibilityConfiguration? configuration;

    internal static BrowserCompatibilityConfiguration? Configuration => Volatile.Read(ref configuration);

    /// <summary>Публикует неизменные правила запуска процесса; смена движка существующего представления запрещена.</summary>
    internal static void Initialize(BrowserCompatibilityConfiguration value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (Interlocked.CompareExchange(ref configuration, value, null) is not null)
            throw new InvalidOperationException("Electronic form browser policy is already initialized.");
    }
}
