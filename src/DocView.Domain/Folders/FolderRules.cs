namespace DocView.Domain;

/// <summary>Message direction relative to the employee owning the destination work folder.</summary>
public enum FolderRuleMode : byte
{
    /// <summary>The folder's owner sent a document message.</summary>
    Sent = 1,
    /// <summary>The folder's owner received a document message.</summary>
    Received = 2
}

/// <summary>Independent legacy document-type expansion choices; exact matching is always included.</summary>
[Flags]
public enum FolderRuleTypeExpansion : byte
{
    /// <summary>Only the selected type.</summary>
    Exact = 0,
    /// <summary>Also strict descendants of the selected type.</summary>
    Descendants = 1,
    /// <summary>Also siblings under an unnamed synonym parent.</summary>
    Synonyms = 2
}

/// <summary>Persisted sorting conditions, with absence represented by null rather than hidden enabled flags.</summary>
/// <remarks>Used by the folder rule editor and manual/automatic matchers. Name is trimmed on save;
/// message text is preserved verbatim. Opposite participant fields of existing records are retained until
/// the editor explicitly changes direction. The unavailable NotMessageText option has no persistence contract.</remarks>
public sealed record FolderRuleDefinition(string Name, FolderRuleMode Mode = FolderRuleMode.Received,
    int? SenderId = null, int? RecipientId = null, int? SignerId = null, int? TypeId = null,
    FolderRuleTypeExpansion TypeExpansion = FolderRuleTypeExpansion.Descendants | FolderRuleTypeExpansion.Synonyms,
    int? PersonId = null, int? RelatedDocumentId = null, string? MessageText = null,
    int? NotSignerId = null, int? NotPersonId = null, int? UnrelatedDocumentId = null)
{
    /// <summary>Checks bounded text, positive identities and supported flags before calling a provider.</summary>
    /// <remarks>Provider separately verifies reference visibility and lossless encoding in its original storage.</remarks>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > 300 || Name.Contains('\0'))
            throw new ArgumentException("Укажите название правила длиной до 300 символов.");
        if (!Enum.IsDefined(Mode) || ((byte)TypeExpansion & ~3) != 0)
            throw new ArgumentException("Неизвестный режим правила или поиска типов.");
        if (new[] { SenderId, RecipientId, SignerId, TypeId, PersonId, RelatedDocumentId,
            NotSignerId, NotPersonId, UnrelatedDocumentId }.Any(x => x is <= 0))
            throw new ArgumentException("Идентификаторы условий должны быть положительными.");
        if (MessageText is { } text && (text.Length is 0 or > 300 || text.Contains('\0')))
            throw new ArgumentException("Текст условия должен содержать от 1 до 300 символов.");
        if (new[] { SenderId, RecipientId, SignerId, TypeId, PersonId, RelatedDocumentId,
            NotSignerId, NotPersonId, UnrelatedDocumentId }.All(x => x is null) && MessageText is null)
            throw new ArgumentException("Добавьте хотя бы одно условие правила.");
    }
}

/// <summary>Complete detached rule revision; audit and all conditions participate in optimistic concurrency.</summary>
public sealed record FolderRuleSnapshot(int Id, WorkFolderKey Destination, FolderRuleDefinition Definition,
    int ModifiedBy, DateTime ModifiedUtc);

/// <summary>One ordered bounded rule page for an authorized non-root destination.</summary>
public sealed record FolderRulePage(IReadOnlyList<FolderRuleSnapshot> Items, bool HasMore);

/// <summary>Captured manual application scope; root means null and the owner must match the rule destination.</summary>
/// <remarks>Preview is advisory. Native execution preserves its original server scope after a non-atomic preflight.</remarks>
public sealed record FolderRuleApplyRequest(FolderRuleSnapshot Rule, WorkFolderKey Source, bool IncludeSubfolders)
{
    /// <summary>Rejects malformed identities or cross-owner scope without trusting loaded UI permissions.</summary>
    public void Validate()
    {
        if (Rule.Id <= 0 || Rule.Destination.FolderId is null || Source.EmployeeId != Rule.Destination.EmployeeId)
            throw new ArgumentException("Правило и исходная папка должны принадлежать одному рабочему пространству.");
        Rule.Definition.Validate();
    }
}

/// <summary>Explicit outcomes for safe editor recovery; a denied/missing result never grants a permission.</summary>
public enum FolderRuleOutcome
{
    /// <summary>A write or read completed with a confirmed receipt.</summary>
    Completed,
    /// <summary>The unchanged editor required no write or audit update.</summary>
    Unchanged,
    /// <summary>The captured folder/rule is no longer available to this principal.</summary>
    Unavailable,
    /// <summary>Someone changed the captured rule revision.</summary>
    Stale,
    /// <summary>Another rule in the destination already has this name.</summary>
    DuplicateName,
    /// <summary>Another rule in the destination already has these conditions.</summary>
    DuplicateConditions,
    /// <summary>Text cannot be stored without loss in the original column encoding.</summary>
    InvalidEncoding,
    /// <summary>A selected condition identity is missing or unauthorized.</summary>
    InvalidReference,
    /// <summary>The action exceeds a declared bounded match/history capacity.</summary>
    CapacityExceeded,
    /// <summary>The operation returned normally without exact causally attributed transitions; refresh, never invent undo entries.</summary>
    AppliedWithoutTransitionReceipt
}

/// <summary>Confirmed post-trigger rule state, or a conflict with no mutation.</summary>
public sealed record FolderRuleWriteResult(FolderRuleOutcome Outcome, FolderRuleSnapshot? Rule = null);

/// <summary>Complete verified deletion series; partial/unknown source effects are surfaced as a typed failure.</summary>
public sealed record FolderRuleDeleteResult(FolderRuleOutcome Outcome, int Deleted = 0);

/// <summary>Read-only match counts and a bounded identity sample; never retains document contents or visual objects.</summary>
public sealed record FolderRulePreview(FolderRuleOutcome Outcome, int Matched = 0, int WouldAdd = 0,
    int WouldRemoveRoot = 0, IReadOnlyList<int>? Sample = null)
{
    /// <summary>The underlying operation uses the legacy authorized-view scope; root/subtree may include other visible workspaces.</summary>
    public bool UsesAuthorizedViewScope { get; init; }
}

/// <summary>Exact transitions only when supplied by the owning operation; acknowledged-without-receipt cannot enter undo history.</summary>
public sealed record FolderRuleApplyResult(FolderRuleOutcome Outcome, int Matched = 0, WorkBatchReceipt? Receipt = null);
