namespace DocView.Application;

/// <summary>Original per-operator message settings; nullable DB fields use these legacy defaults only in memory.</summary>
public sealed record MessagePreferences(bool NotifyMessage = true, int ReadTimeout = 5000,
    bool DeleteConfirm = true, bool GotoNext = true, bool MessageOnEndSign = true, byte ReadOnEndWork = 2)
{
    /// <summary>Validates the legacy three-state end-work choice; nonpositive timeout disables automatic reading.</summary>
    public void Validate() { if (ReadOnEndWork > 2) throw new ArgumentOutOfRangeException(nameof(ReadOnEndWork)); }
}

/// <summary>Original operator view boundary; no default initialization, extra fields or automatic retries.</summary>
public interface IMessagePreferenceStore
{
    /// <summary>Reads the authenticated operator's existing row; absent mapping is an error, not defaults to persist.</summary>
    Task<MessagePreferences> ReadAsync(CancellationToken token);
    /// <summary>Writes the explicit changed original fields once; false means no existing row changed.</summary>
    Task<bool> SaveAsync(MessagePreferences original, MessagePreferences next, CancellationToken token);
}

/// <summary>Optional typed global-settings composition carried by the existing operator language source.</summary>
public interface IOperatorMessagePreferences
{
    /// <summary>Same explicit native/demo boundary as the language store, never a fallback.</summary>
    IMessagePreferenceStore MessagePreferences { get; }
}
