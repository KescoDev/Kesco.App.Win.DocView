using System.Collections.Immutable;
using System.Text.Json;
using DocView.Application;

namespace DocView.Presentation.Core;

public sealed record NamedManagementFilter(string Name, ManagementFilters Conditions);

/// <summary>Версионируемые пользовательские селекторы без секретных данных. Произвольный ввод не получает автоматического разрешения сохранения.</summary>
public sealed record ManagementFilterSettings
{
    public const int CurrentVersion = 2;
    public const int MaximumBytes = 65536;
    public int Version { get; init; } = CurrentVersion;
    public ManagementFilters Last { get; init; } = new();
    public ImmutableArray<NamedManagementFilter> Named { get; init; } = [];
    public double LastSlowThreshold { get; init; } = 1000;
    public static ManagementFilters Safe(ManagementFilters value)
    {
        if (value is null) throw new ArgumentException("ConsoleSettingsInvalid");
        value = value.Validate();
        bool dropped = value.Search.Length > 0 || value.SqlText.Length > 0 || value.ConnectionSearch.Length > 0 || value.ComponentContains.Length > 0;
        var safe = (value with { Search = "", SqlText = "", ConnectionSearch = "", ComponentContains = "",
            Quick = dropped ? ManagementQuickFilter.Custom : value.Quick }).Validate();
        if (safe.ComponentIds.Any(id => id.Length != 64 || !id.All(Uri.IsHexDigit))
            || safe.ConnectionIds.Any(id => !SafeConnectionId(id))) throw new ArgumentException("UnsafeFilterSelector");
        return safe;
    }
    private static bool SafeConnectionId(string value)
    {
        string[] parts = value.Split('/');
        return parts.Length == 2 && parts[0] is "DS_doc" or "DS_user" or "DS_person" or "DS_buh"
            && (Guid.TryParseExact(parts[1], "N", out _) || parts[1] is "NotProvided" or "Unknown");
    }
    public ManagementFilterSettings Sanitize()
    {
        if (Version != CurrentVersion || !double.IsFinite(LastSlowThreshold) || LastSlowThreshold < 0
            || !Named.IsDefault && Named.Length > 16) throw new ArgumentException("ConsoleSettingsInvalid");
        var named = Named.IsDefault ? ImmutableArray<NamedManagementFilter>.Empty : Named;
        if (named.Any(x => x is null || string.IsNullOrWhiteSpace(x.Name) || x.Name.Length > 80 || x.Name.Any(char.IsControl)))
            throw new ArgumentException("FilterNameLimit80");
        return this with { Last = Safe(Last), Named = named.Select(x => x with { Conditions = Safe(x.Conditions) }).ToImmutableArray() };
    }
    public ManagementFilterSettings SaveNamed(string name, ManagementFilters value)
    {
        var named = (Named.IsDefault ? [] : Named).Where(x => !x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        named.Add(new(name, Safe(value))); return (this with { Named = named.ToImmutableArray() }).Sanitize();
    }
    public static ManagementFilterSettings Read(string json, out bool migrated)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaximumBytes) throw new ArgumentException("ConsoleSettingsSizeLimit");
        using var document = JsonDocument.Parse(json);
        migrated = !document.RootElement.TryGetProperty("Version", out _);
        if (!migrated) return (JsonSerializer.Deserialize<ManagementFilterSettings>(json) ?? new()).Sanitize();
        var old = JsonSerializer.Deserialize<LegacySettings>(json) ?? new();
        var state = new ManagementFilters
        {
            Presentation = old.Preset, Importance = old.ErrorsOnly || old.MinimumLevel is "Error" or "Critical" or "Fatal" ? ManagementImportance.Errors
                : old.MinimumLevel == "Warning" ? ManagementImportance.WarningsAndErrors : ManagementImportance.All,
            State = old.ActiveOnly ? ManagementExecutionState.Active : ManagementExecutionState.All,
            DatabaseKeys = old.DatabaseKey is "DS_doc" or "DS_user" or "DS_person" or "DS_buh" ? [old.DatabaseKey] : [],
            DurationGreaterThan = old.MinimumDuration is { } ms && double.IsFinite(ms) && ms >= 0 ? ms : null,
            OperationId = old.OperationId, Since = old.Since
        }.Validate();
        return new() { Last = state, LastSlowThreshold = state.DurationGreaterThan ?? 1000 };
    }
    private sealed record LegacySettings(ManagementPreset Preset = ManagementPreset.Normal, bool ErrorsOnly = false, bool ActiveOnly = false,
        string DatabaseKey = "", double? MinimumDuration = null, Guid? OperationId = null, DateTimeOffset? Since = null, string MinimumLevel = "Verbose");
}
