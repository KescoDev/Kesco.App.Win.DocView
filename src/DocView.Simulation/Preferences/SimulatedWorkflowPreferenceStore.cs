using DocView.Application;

namespace DocView.Simulation;

/// <summary>Явные независимые демонстрационные настройки операций с сохранением исходного служебного значения «не присваивать».</summary>
public sealed class SimulatedWorkflowPreferenceStore : IWorkflowPreferenceStore
{
    private WorkflowPreferences current = new();
    /// <inheritdoc />
    public Task<WorkflowPreferences> ReadAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(current); }
    /// <inheritdoc />
    public Task<bool> SaveAsync(WorkflowPreferences original, WorkflowPreferences next, CancellationToken token)
    { next.Validate(); token.ThrowIfCancellationRequested(); current = next with { FolderRefreshMinutes = next.FolderRefreshMinutes ?? current.FolderRefreshMinutes }; return Task.FromResult(true); }
}
