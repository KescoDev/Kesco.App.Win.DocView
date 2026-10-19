namespace DocView.Application;

/// <summary>Remaining original operator workflow settings; a null refresh cadence means source sentinel/no assignment.</summary>
public sealed record WorkflowPreferences(bool BarcodeMultipleDocuments = true, bool PersonalMailingListsFirst = true,
    bool ShowNews = false, byte? FolderRefreshMinutes = null, string PersonPrinter = "")
{
    /// <summary>Bounds the original printer name; never installs a device or grants access.</summary>
    public void Validate() { if (PersonPrinter is null || PersonPrinter.Length > 512 || PersonPrinter.Any(char.IsControl)) throw new InvalidDataException("Invalid printer preference."); }
}

/// <summary>Existing settings view only; B consumers own operation deadlines, reread after uncertain writes and lifetime.</summary>
public interface IWorkflowPreferenceStore
{
    /// <summary>Reads an existing authenticated operator row without running the source initializer.</summary>
    Task<WorkflowPreferences> ReadAsync(CancellationToken token);
    /// <summary>One explicit changed-field update; null FolderRefreshMinutes never assigns that field.</summary>
    Task<bool> SaveAsync(WorkflowPreferences original, WorkflowPreferences next, CancellationToken token);
}

/// <summary>Optional DEP-A19 source available through the existing explicit native/demo language composition.</summary>
public interface IOperatorWorkflowPreferences
{
    /// <summary>Source, not a native fallback; no operation starts merely by obtaining this port.</summary>
    IWorkflowPreferenceStore WorkflowPreferences { get; }
}
