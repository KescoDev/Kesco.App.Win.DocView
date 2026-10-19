namespace DocView.Infrastructure;

/// <summary>Process-local environment adapter; never writes user/system environment or HKCU.</summary>
public interface IManagementSessionEnvironment
{
    /// <summary>Reads one explicitly selected resident variable.</summary>
    string? Read(string key);
    /// <summary>Changes one explicitly confirmed resident variable.</summary>
    void Write(string key, string? value);
}

/// <summary>Runs inside the diagnostic host's resident process, not the console observer.</summary>
public sealed class ManagementSessionEnvironment : IManagementSessionEnvironment
{
    /// <inheritdoc />
    public string? Read(string key) => Environment.GetEnvironmentVariable(key, EnvironmentVariableTarget.Process);
    /// <inheritdoc />
    public void Write(string key, string? value) => Environment.SetEnvironmentVariable(key, value, EnvironmentVariableTarget.Process);
}

/// <summary>Explicit single-variable request; values remain in live authenticated IPC only.</summary>
public sealed record ManagementEnvironmentEdit(string Key, string? ExpectedValue, string? NewValue);
/// <summary>Detached live-only result. Conflict does not overwrite another editor's value.</summary>
public sealed record ManagementEnvironmentResult(string Key, string? Value, string Code);
