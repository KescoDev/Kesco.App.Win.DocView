using DocView.Application;

namespace DocView.Simulation;

/// <summary>Явное демонстрационное состояние языка; не участвует в реальном хранении и резервной подмене.</summary>
public sealed class SimulatedOperatorLanguageStore : IOperatorLanguageStore, IOperatorMessagePreferences, IOperatorFaxPreferences, IOperatorWorkflowPreferences
{
    /// <inheritdoc />
    public IWorkflowPreferenceStore WorkflowPreferences { get; } = new SimulatedWorkflowPreferenceStore();
    /// <inheritdoc />
    public IFaxPreferenceStore FaxPreferences { get; } = new SimulatedFaxPreferenceStore();
    /// <inheritdoc />
    public IMessagePreferenceStore MessagePreferences { get; } = new SimulatedMessagePreferenceStore();
    private string current = "ru";
    /// <inheritdoc />
    public Task<IReadOnlyList<OperatorLanguageOption>> ReadOptionsAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<OperatorLanguageOption>>([new("ru", "Русский"), new("en", "English"), new("et", "Eesti")]);
    }
    /// <inheritdoc />
    public Task<string?> ReadAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult<string?>(current); }
    /// <inheritdoc />
    public Task<bool> SaveAsync(string code, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!OperatorLanguage.IsSupported(code)) throw new ArgumentOutOfRangeException(nameof(code));
        current = code; return Task.FromResult(true);
    }
}
