using System.Runtime.Versioning;
using DocView.Application;
using Microsoft.Data.SqlClient;
using Microsoft.Win32;

namespace DocView.DataAccess;

/// <summary>One-key optimistic write boundary; fixtures implement this without accessing real HKCU.</summary>
public interface IManagementConnectionWriter : ILegacyDatabaseConfigurationSource
{
    bool TryWrite(string key, bool expectedExists, object? expectedValue, string newValue);
}

/// <summary>Uses the existing authoritative registry-first resolver, with an explicit secret draft.</summary>
public sealed class ManagementConnectionEditor(IManagementConnectionWriter source) : IManagementConnectionEditor
{
    /// <inheritdoc />
    public IConnectionDraft Open(string key)
    {
        var role = Enum.GetValues<LegacyDatabaseRole>().SingleOrDefault(x => LegacyDatabaseConnections.KeyFor(x) == key);
        if (LegacyDatabaseConnections.KeyFor(role) != key) throw new ArgumentException("Unknown DS key.");
        var original = source.ReadRegistry(key);
        var captured = new CapturedSource(key, original, source.ReadEnvironment(key));
        string? issue = null; LegacyDatabaseConnection? resolved = null;
        try { resolved = LegacyDatabaseConnections.Resolve(role, captured); }
        catch (DatabaseConfigurationException error) { issue = error.Code; }
        return new Draft(source, role, original, resolved?.Configured == true ? resolved.RequiredValue() : "", issue,
            original.Exists ? "HKCU" : captured.EnvironmentValue is null ? "Missing" : "Environment");
    }
    private sealed record CapturedSource(string Key, (bool Exists, object? Value) Registry, string? EnvironmentValue) : ILegacyDatabaseConfigurationSource
    {
        public (bool Exists, object? Value) ReadRegistry(string key) => key == Key ? Registry : (false, null);
        public string? ReadEnvironment(string key) => key == Key ? EnvironmentValue : null;
    }
    private sealed class Draft(IManagementConnectionWriter writer, LegacyDatabaseRole role, (bool Exists, object? Value) original,
        string initial, string? issue, string origin) : IConnectionDraft
    {
        private SqlConnectionStringBuilder builder = new(initial);
        private string baseline = initial;
        private (bool Exists, object? Value) expected = original;
        private string? configurationIssue = issue;
        public ConnectionSummary Summary => new(LegacyDatabaseConnections.KeyFor(role), origin, builder.DataSource,
            builder.InitialCatalog, builder.IntegratedSecurity ? "Windows" : "SQL", configurationIssue);
        public bool Changed => builder.ConnectionString != baseline;
        public IReadOnlyList<string> Differences
        {
            get
            {
                var before = new SqlConnectionStringBuilder(baseline);
                return builder.Keys.Cast<string>().Union(before.Keys.Cast<string>()).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(key => !Equals(before[key], builder[key])).Select(key => key + ": " + Mask(key, before[key]) + " → " + Mask(key, builder[key])).ToArray();
            }
        }
        private static string Mask(string key, object value) => key.Contains("Password", StringComparison.OrdinalIgnoreCase)
            || key.Contains("User ID", StringComparison.OrdinalIgnoreCase) ? "[MASKED]" : Convert.ToString(value) ?? "";
        public IReadOnlyDictionary<string, string> DisplayFields => builder.Keys.Cast<string>()
            .Where(builder.ShouldSerialize).ToDictionary(x => x, x => x.Contains("Password", StringComparison.OrdinalIgnoreCase)
                || x.Contains("User ID", StringComparison.OrdinalIgnoreCase) ? "[MASKED]" : Convert.ToString(builder[x]) ?? "");
        public ConnectionEditResult SetField(string name, string value)
        {
            try { var copy = new SqlConnectionStringBuilder(builder.ConnectionString); copy[name] = value; builder = copy; return new(true, "DraftChanged"); }
            catch (ArgumentException) { return new(false, "InvalidField"); }
        }
        public ConnectionEditResult SetConnectionString(string value)
        {
            if (value.Length > 16384) return new(false, "ValueTooLong");
            try { builder = new(value); return new(true, "DraftChanged"); }
            catch (ArgumentException) { return new(false, "InvalidSyntax"); }
        }
        public ConnectionEditResult Validate()
        {
            try { LegacyDatabaseConnections.Resolve(role, new CapturedSource(Summary.Key, (true, builder.ConnectionString), null)); return new(true, "Valid"); }
            catch (DatabaseConfigurationException error) { return new(false, error.Code); }
        }
        public async Task<ConnectionEditResult> TestAsync(CancellationToken token = default)
        {
            var validation = Validate(); if (!validation.Success) return validation;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(5));
            var bounded = new SqlConnectionStringBuilder(builder.ConnectionString) { ConnectTimeout = 5, ConnectRetryCount = 0, Pooling = false };
            try { await using var connection = new SqlConnection(bounded.ConnectionString); await connection.OpenAsync(deadline.Token); return new(true, "Connected"); }
            catch (OperationCanceledException) { return new(false, token.IsCancellationRequested ? "Cancelled" : "Timeout"); }
            catch (SqlException) { return new(false, "ConnectionFailed"); }
            catch (InvalidOperationException) { return new(false, "ConnectionFailed"); }
        }
        public ConnectionEditResult Save()
        {
            var validation = Validate(); if (!validation.Success) return validation;
            if (!Changed) return new(true, "Unchanged");
            try
            {
                if (!writer.TryWrite(Summary.Key, expected.Exists, expected.Value, builder.ConnectionString)) return new(false, "ConflictReloadRequired");
                baseline = builder.ConnectionString; expected = (true, baseline); configurationIssue = null;
                return new(true, "SavedRestartRequired");
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            { return new(false, "RegistryWriteFailed"); }
        }
        public override string ToString() => $"ConnectionDraft({Summary.Key})";
    }
}

/// <summary>Explicit-save HKCU adapter, with cross-process optimistic edits serialized per selected key.</summary>
[SupportedOSPlatform("windows")]
public sealed class CurrentUserManagementConnectionWriter : IManagementConnectionWriter
{
    private readonly LegacyDatabaseConnections.CurrentUserSource source = new();
    /// <inheritdoc />
    public (bool Exists, object? Value) ReadRegistry(string key) => source.ReadRegistry(key);
    /// <inheritdoc />
    public string? ReadEnvironment(string key) => source.ReadEnvironment(key);
    /// <inheritdoc />
    public bool TryWrite(string key, bool expectedExists, object? expectedValue, string newValue)
    {
        if (key is not ("DS_doc" or "DS_user" or "DS_person" or "DS_buh")) throw new ArgumentException("Unknown DS key.");
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        string sid = identity.User?.Value ?? throw new UnauthorizedAccessException();
        using var mutex = new Mutex(false, @"Local\DocView.ConnectionEditor." + sid + "." + key);
        bool held = false;
        try
        {
            try { held = mutex.WaitOne(TimeSpan.FromSeconds(2)); } catch (AbandonedMutexException) { held = true; }
            if (!held) return false;
            var current = source.ReadRegistry(key);
            if (current.Exists != expectedExists || !Equals(current.Value, expectedValue)) return false;
            using var root = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Kesco", writable: true);
            root.SetValue(key, newValue, RegistryValueKind.String); return true;
        }
        finally { if (held) mutex.ReleaseMutex(); }
    }
}
