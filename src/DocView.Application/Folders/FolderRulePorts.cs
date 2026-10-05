using DocView.Domain;

namespace DocView.Application;

/// <summary>Authorized, bounded rule reads used by the list/editor; snapshots are detached and grant no write rights.</summary>
public interface IFolderRuleReader
{
    /// <summary>Null denotes unavailable destination; an empty page denotes a visible folder without rules.</summary>
    Task<FolderRulePage?> ReadAsync(WorkFolderKey destination, PageRequest page, CancellationToken token);
}

/// <summary>CRUD boundary separate from rule execution; implementations recheck rights and revisions atomically.</summary>
public interface IFolderRuleWriter
{
    /// <summary>Saves without applying. Null original creates; otherwise every original field is compared under a lock.</summary>
    Task<FolderRuleWriteResult> SaveAsync(WorkFolderKey destination, FolderRuleDefinition definition,
        FolderRuleSnapshot? original, CancellationToken token);
    /// <summary>Deletes the captured revisions as one action; a single unavailable/stale rule cancels the whole write.</summary>
    Task<FolderRuleDeleteResult> DeleteRulesAsync(IReadOnlyList<FolderRuleSnapshot> originals, CancellationToken token);
}

/// <summary>Manual sorting boundary; save and server-side message delivery are different workflows.</summary>
public interface IFolderRuleApplication
{
    /// <summary>Reads counts without changing memberships; at most 100 sample identities escape the provider.</summary>
    Task<FolderRulePreview> PreviewAsync(FolderRuleApplyRequest request, CancellationToken token);
    /// <summary>Applies once through the provider's original boundary; absence of exact transition evidence has a distinct outcome.</summary>
    Task<FolderRuleApplyResult> ApplyAsync(FolderRuleApplyRequest request, CancellationToken token);
}

/// <summary>Safe dependency failure with a correlation ID; never exposes SQL, connection strings or rule text.</summary>
public sealed class FolderRuleException(string operationId) : Exception($"Операция правил папки не подтверждена. Код: {operationId}.");
