using DocView.Application;

namespace DocView.Simulation;

/// <summary>Explicit independent demo workflow settings, preserving the source no-assignment sentinel.</summary>
public sealed class SimulatedWorkflowPreferenceStore : IWorkflowPreferenceStore
{
    private WorkflowPreferences current = new();
    /// <inheritdoc />
    public Task<WorkflowPreferences> ReadAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(current); }
    /// <inheritdoc />
    public Task<bool> SaveAsync(WorkflowPreferences original, WorkflowPreferences next, CancellationToken token)
    { next.Validate(); token.ThrowIfCancellationRequested(); current = next with { FolderRefreshMinutes = next.FolderRefreshMinutes ?? current.FolderRefreshMinutes }; return Task.FromResult(true); }
}
