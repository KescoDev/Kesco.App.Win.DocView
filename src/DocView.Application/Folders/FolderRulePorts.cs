using DocView.Domain;

namespace DocView.Application;

/// <summary>Authorized, bounded rule reads used by the list/editor; snapshots are detached and grant no write rights.</summary>
public interface IFolderRuleReader
{
    /// <summary>Null denotes unavailable destination; an empty page denotes a visible folder without rules.</summary>
    Task<FolderRulePage?> ReadAsync(WorkFolderKey destination, PageRequest page, CancellationToken token);
}

/// <summary>CRUD boundary separate from execution; source writes follow read-only revision/rights checks without an atomic CAS promise.</summary>
public interface IFolderRuleWriter
{
    /// <summary>Saves without applying. Null original creates; otherwise read-only preflight compares every captured field.</summary>
    Task<FolderRuleWriteResult> SaveAsync(WorkFolderKey destination, FolderRuleDefinition definition,
        FolderRuleSnapshot? original, CancellationToken token);
    /// <summary>Preflights the captured set, then deletes in source order; failures may preserve an independently verified prefix.</summary>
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
public sealed class FolderRuleException : Exception
{
    /// <summary>Whether a source command may have changed rule state; never proof of rollback.</summary>
    public bool MayHaveChangedRules { get; }
    /// <summary>Number of normally acknowledged individual deletions independently verified before the failure.</summary>
    public int VerifiedDeleted { get; }
    /// <summary>Creates a safe outcome with no rule text, SQL or driver exception payload.</summary>
    public FolderRuleException(string operationId, bool mayHaveChangedRules = false, int verifiedDeleted = 0)
        : base($"Операция правил папки не подтверждена. Проверено удалений: {verifiedDeleted}. Обновите список. Код: {operationId}.")
    {
        if (verifiedDeleted is < 0 or > 200 || verifiedDeleted > 0 && !mayHaveChangedRules)
            throw new ArgumentException("Invalid rule failure prefix.");
        MayHaveChangedRules = mayHaveChangedRules; VerifiedDeleted = verifiedDeleted;
    }
}
