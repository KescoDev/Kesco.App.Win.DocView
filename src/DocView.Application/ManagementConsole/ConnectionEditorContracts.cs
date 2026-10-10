namespace DocView.Application;

/// <summary>Non-secret provenance shown independently for each legacy key.</summary>
public sealed record ConnectionSummary(string Key, string Source, string Server, string Database, string Authentication, string? Issue);
/// <summary>Result of an explicit draft action, never a provider exception or connection value.</summary>
public sealed record ConnectionEditResult(bool Success, string Code);
/// <summary>Owned in-memory secret draft. No serialization, logging or plaintext backup is permitted.</summary>
public interface IConnectionDraft
{
    ConnectionSummary Summary { get; }
    IReadOnlyDictionary<string, string> DisplayFields { get; }
    bool Changed { get; }
    /// <summary>Original old/new values for live-terminal Save review only; never serialize these differences.</summary>
    IReadOnlyList<string> Differences => [];
    ConnectionEditResult SetField(string name, string value);
    ConnectionEditResult SetConnectionString(string value);
    ConnectionEditResult Validate();
    Task<ConnectionEditResult> TestAsync(CancellationToken token = default);
    ConnectionEditResult Save();
}
/// <summary>Explicit operator editor, separate from read-only startup resolution.</summary>
public interface IManagementConnectionEditor
{
    IConnectionDraft Open(string key);
}
