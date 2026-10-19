using DocView.Application;

namespace DocView.Simulation;

/// <summary>Явное демонстрационное хранилище настроек в памяти; не используется взамен реального хранения при ошибке.</summary>
public sealed class SimulatedMessagePreferenceStore : IMessagePreferenceStore
{
    private MessagePreferences current = new();
    /// <inheritdoc />
    public Task<MessagePreferences> ReadAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(current); }
    /// <inheritdoc />
    public Task<bool> SaveAsync(MessagePreferences original, MessagePreferences next, CancellationToken token)
    { token.ThrowIfCancellationRequested(); next.Validate(); current = next; return Task.FromResult(true); }
}
