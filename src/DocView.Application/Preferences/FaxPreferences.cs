namespace DocView.Application;

/// <summary>Original authenticated operator fax filters; defaults are in-memory only.</summary>
public sealed record FaxPreferences(bool IncomingUnsavedOnly = true, bool OutgoingUnsavedOnly = false);

/// <summary>Original two view fields only; no initialization, retries or synthetic native fallback.</summary>
public interface IFaxPreferenceStore
{
    /// <summary>Reads the existing authenticated operator row; absent mapping is an error.</summary>
    Task<FaxPreferences> ReadAsync(CancellationToken token);
    /// <summary>Confirms one changed-field update, returning false for an absent existing mapping.</summary>
    Task<bool> SaveAsync(FaxPreferences original, FaxPreferences next, CancellationToken token);
}

/// <summary>DEP-A19 optional composition for the existing language/source owner, consumed by B's fax integration.</summary>
public interface IOperatorFaxPreferences
{
    /// <summary>Native or explicitly demo source, with no fallback between them.</summary>
    IFaxPreferenceStore FaxPreferences { get; }
}
