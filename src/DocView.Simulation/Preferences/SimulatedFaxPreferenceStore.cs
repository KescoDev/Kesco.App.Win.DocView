using DocView.Application;

namespace DocView.Simulation;

/// <summary>Явные демонстрационные настройки факсов, а не запасная реальная запись.</summary>
public sealed class SimulatedFaxPreferenceStore : IFaxPreferenceStore
{
    private FaxPreferences current = new();
    /// <inheritdoc />
    public Task<FaxPreferences> ReadAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(current); }
    /// <inheritdoc />
    public Task<bool> SaveAsync(FaxPreferences original, FaxPreferences next, CancellationToken token)
    { token.ThrowIfCancellationRequested(); current = next; return Task.FromResult(true); }
}
