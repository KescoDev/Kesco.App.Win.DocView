namespace DocView.Domain;

/// <summary>One current-operator query name/identity; XML is fetched only when explicitly opened.</summary>
public sealed record SavedQuerySummary(int Id, string Name);
/// <summary>Owned original XML and name used as the optimistic write/delete snapshot; never log its contents.</summary>
public sealed record SavedQuerySnapshot(int Id, string Name, string Xml);
/// <summary>Bounded stable-name page with a server look-ahead row.</summary>
public sealed record SavedQueryPage(IReadOnlyList<SavedQuerySummary> Items, bool HasMore);

/// <summary>Outcome of an authorized saved-query mutation; no retries are implied.</summary>
public enum SavedQueryOutcome
{
    /// <summary>Write/delete committed successfully.</summary>
    Completed,
    /// <summary>An existing name requires explicit GUI overwrite confirmation.</summary>
    NameConflict,
    /// <summary>Source or confirmed conflict changed after it was read.</summary>
    Changed,
    /// <summary>Source is no longer accessible/present.</summary>
    Missing,
    /// <summary>No unique current operator could be resolved.</summary>
    NoOperator,
    /// <summary>Existing owner/name duplicates make a safe overwrite ambiguous.</summary>
    AmbiguousName,
    /// <summary>Legacy column encoding/size cannot preserve the original name or XML (DIV-029).</summary>
    EncodingUnsupported
}

/// <summary>Confirmed mutation outcome, with an optional captured conflict requiring an explicit decision.</summary>
public sealed record SavedQueryReceipt(SavedQueryOutcome Outcome, int? Id = null, SavedQuerySnapshot? Conflict = null);

/// <summary>Confirmed independent original commands retained if a later saved-query step fails.</summary>
[Flags]
public enum SavedQueryConfirmedSteps
{
    /// <summary>No original mutation completion has been observed.</summary>
    None = 0,
    /// <summary>The explicitly confirmed conflicting query was deleted.</summary>
    ConflictDeleted = 1,
    /// <summary>Original save/rename completed for the actual returned source identity.</summary>
    SourceWritten = 2,
    /// <summary>The explicitly requested query deletion completed.</summary>
    QueryDeleted = 4
}

/// <summary>Immutable save/rename request; source/conflict snapshots bind writes to data explicitly reviewed by the user.</summary>
/// <remarks>Application validates the XML envelope but saves original text, including reviewable invalid criteria.
/// Source null means save as new. Conflict is supplied only following explicit overwrite confirmation.</remarks>
public sealed class SavedQueryWrite
{
    /// <summary>Original nonblank name, never silently truncated.</summary>
    public string Name { get; }
    /// <summary>Original bounded XML, not the normalized search copy.</summary>
    public string Xml { get; }
    /// <summary>Expected existing query, or null for creation.</summary>
    public SavedQuerySnapshot? Source { get; }
    /// <summary>Exact conflict reviewed and confirmed for overwrite, or null.</summary>
    public SavedQuerySnapshot? ConfirmedConflict { get; }
    /// <summary>Uses the original one-column Rename contract and its write-before-conflict-delete order.</summary>
    public bool RenameOnly { get; }
    /// <summary>Captures inputs and validates identity/string bounds before any persistence side effect.</summary>
    public SavedQueryWrite(string name, string xml, SavedQuerySnapshot? source = null, SavedQuerySnapshot? confirmedConflict = null, bool renameOnly = false)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 300) throw new ArgumentException("Query name must contain 1–300 characters.", nameof(name));
        ArgumentNullException.ThrowIfNull(xml);
        if (xml.Length > 262144) throw new ArgumentException("Saved XML exceeds capacity.", nameof(xml));
        Validate(source); Validate(confirmedConflict);
        if (renameOnly && (source is null || source.Xml != xml)) throw new ArgumentException("Rename requires unchanged original XML and an existing source.");
        Name = name; Xml = xml; Source = source; ConfirmedConflict = confirmedConflict; RenameOnly = renameOnly;
    }
    /// <summary>Rejects snapshots that cannot be a valid captured read.</summary>
    public static void Validate(SavedQuerySnapshot? snapshot)
    {
        if (snapshot is not null && (snapshot.Id <= 0 || snapshot.Name.Length is < 1 or > 300 || snapshot.Xml.Length > 262144))
            throw new ArgumentException("Invalid saved-query snapshot.");
    }
}
