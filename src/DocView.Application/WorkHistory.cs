using DocView.Domain;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>One user action in shared history; concrete types retain the exact arguments required for replay.</summary>
public abstract record ArchiveHistoryEntry(int DocumentId)
{
    /// <summary>Non-sensitive description for history menus; no document/message body is retained.</summary>
    public abstract string Caption { get; }
}

/// <summary>One complete work action with actual transitions for every affected document and folder.</summary>
public sealed record WorkHistoryEntry(IReadOnlyList<WorkMembershipChange> Changes) : ArchiveHistoryEntry(Changes[0].DocumentId)
{
    /// <summary>Non-sensitive description used by history menus; no message/document body is retained.</summary>
    public override string Caption => $"Изменение расположений: документов {Changes.Select(x => x.DocumentId).Distinct().Count()}, расположений {Changes.Count}";
}

/// <summary>Legacy message history captures the whole original range, including for an initial max-only unread command.</summary>
public sealed record MessageHistoryEntry(MessageReadReceipt Receipt) : ArchiveHistoryEntry(Receipt.DocumentId)
{
    /// <inheritdoc />
    public override string Caption => $"{(Receipt.WasRead ? "Прочитано" : "Непрочитано")}: документ {DocumentId}, сотрудник {Receipt.EmployeeId}";
}

/// <summary>Shared-origin membership action; replay cannot acquire the owner's normal work or root permissions.</summary>
public sealed record SharedWorkHistoryEntry(SharedFolderKey Folder, IReadOnlyList<WorkMembershipChange> Changes) : ArchiveHistoryEntry(Changes[0].DocumentId)
{
    /// <inheritdoc />
    public override string Caption => $"Общая папка: документов {Changes.Count}";
}

/// <summary>Application-owned action history, explicitly approved to replace legacy work limitations; used through WorkHistoryViewModel.</summary>
/// <remarks>50 LIFO actions in memory, each bounded to 10000 transitions. Actual changes clear redo; no-op additions do not.
/// End-work restores every removed placement and never reverses its incidental message reading.
/// Explicit/automatic message marks share these stacks and replay captured ranges through MessageReadService.
/// One provider transaction per work action; caller serializes calls and owns returned tasks. No retry or UI dependency.</remarks>
public sealed class WorkHistory(WorkBatchService service, ILogger<WorkHistory>? logger = null, MessageReadService? messages = null,
    SharedFolderService? shared = null, DocumentActionHistoryService? documents = null)
{
    private readonly List<ArchiveHistoryEntry> undo = [];
    private readonly List<ArchiveHistoryEntry> redo = [];
    /// <summary>Shared history bound; older entries are discarded without database work.</summary>
    public const int Capacity = 50;
    /// <summary>Newest-first immutable snapshot for the undo menu.</summary>
    public IReadOnlyList<ArchiveHistoryEntry> Undo => undo.AsEnumerable().Reverse().ToArray();
    /// <summary>Newest-first immutable snapshot for the redo menu.</summary>
    public IReadOnlyList<ArchiveHistoryEntry> Redo => redo.AsEnumerable().Reverse().ToArray();
    /// <summary>Registers only a newly created membership; a duplicate cannot undo a membership owned by an earlier action.</summary>
    public void RecordAdded(WorkPlacementReceipt receipt)
    { if (receipt.Created) RecordChanges([new(receipt.DocumentId, receipt.Placement.Folder, true)]); }
    /// <summary>Registers each confirmed message tuple immediately; caller serializes with other history operations.</summary>
    public void RecordRead(MessageReadReceipt receipt)
    {
        if (messages is null) throw new InvalidOperationException("Message history provider is not configured.");
        MessageReadService.Validate(receipt); Record(new MessageHistoryEntry(receipt));
    }
    /// <summary>Registers one committed action from the provider's transaction receipt, never from a stale presentation snapshot.</summary>
    public void RecordBatch(WorkBatchReceipt receipt)
    { if (receipt.Changes.Count > 0) RecordChanges(receipt.Changes); }
    /// <summary>Registers only actual shared-folder transitions; every replay rechecks its current shared grant.</summary>
    public void RecordShared(SharedFolderKey folder, WorkBatchReceipt receipt)
    {
        if (shared is null) throw new InvalidOperationException("Shared history provider is not configured.");
        if (receipt.Changes.Count == 0) return;
        if (receipt.Changes.Count > 100 || receipt.Changes.Any(x => x.Folder != folder.Membership)) throw new ArgumentException("Invalid shared history scope.");
        Record(new SharedWorkHistoryEntry(folder, Array.AsReadOnly(WorkBatchService.CaptureChanges(receipt.Changes))));
    }
    /// <summary>Registers metadata and editable persons as one confirmed action; a no-op leaves both history stacks intact.</summary>
    public void RecordProperties(DocumentReadContext context, DocumentPropertySnapshot before, DocumentPropertyWrite receipt)
    {
        if (documents is null) throw new InvalidOperationException("Document history service is not configured.");
        if (documents.Capture(context, before, receipt) is { } entry) Record(entry);
    }
    /// <summary>Registers a safe own signature action; any committed non-undoable removal still clears redo.</summary>
    public void RecordSignature(DocumentSignatureSnapshot before, DocumentSignatureReceipt receipt, bool added)
    {
        if (documents is null) throw new InvalidOperationException("Document history service is not configured.");
        if (documents.Capture(before, receipt, added) is { } entry) Record(entry);
        else if (receipt.Outcome == DocumentSignatureOutcome.Committed) redo.Clear();
    }
    /// <summary>Registers exact general-link/order receipts; unsupported form-owned undo still invalidates redo.</summary>
    public void RecordLinks(DocumentLinkScope scope, DocumentLinkReceipt receipt, DocumentLinkProposal? creation = null, DocumentLinkNodeKey? group = null)
    {
        if (documents is null) throw new InvalidOperationException("Document history service is not configured.");
        if (documents.Capture(scope, receipt, creation, group) is { } entry) Record(entry);
        else if (receipt.Outcome == DocumentLinkOutcome.Committed) redo.Clear();
    }
    private void RecordChanges(IReadOnlyList<WorkMembershipChange> changes) =>
        Record(new WorkHistoryEntry(Array.AsReadOnly(WorkBatchService.CaptureChanges(changes))));
    private void Record(ArchiveHistoryEntry entry)
    { if (undo.Count == Capacity) undo.RemoveAt(0); undo.Add(entry); redo.Clear(); }
    /// <summary>Replays up to count entries sequentially; unavailable stops without popping that entry. Work replay never changes messages.</summary>
    /// <remarks>Earlier entries remain committed if a later entry fails, as in legacy multiple-undo.
    /// Confirmed results move stacks even when the desired membership already exists/does not exist.</remarks>
    public async Task<int> ReplayAsync(bool forward, int count, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if (count > Capacity) throw new ArgumentOutOfRangeException(nameof(count));
        var from = forward ? redo : undo; var to = forward ? undo : redo; int completed = 0;
        var watch = Stopwatch.StartNew();
        using var scope = logger?.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = forward ? "WorkHistory.Redo" : "WorkHistory.Undo", ["RequestedCount"] = count });
        logger?.LogInformation("Work history started");
        try
        {
            while (completed < count && from.Count > 0)
            {
                token.ThrowIfCancellationRequested(); var entry = from[^1];
                bool applied;
                ArchiveHistoryEntry replayed = entry;
                if (entry is DocumentLinkHistoryEntry link)
                {
                    var updated = await documents!.ReplayAsync(link, forward, token);
                    applied = updated is not null; if (updated is not null) replayed = updated;
                }
                else if (entry is DocumentLinkOrderHistoryEntry order)
                {
                    var updated = await documents!.ReplayAsync(order, token);
                    applied = updated is not null; if (updated is not null) replayed = updated;
                }
                else if (entry is DocumentPropertyHistoryEntry property)
                {
                    var updated = await documents!.ReplayAsync(property, forward, token);
                    applied = updated is not null; if (updated is not null) replayed = updated;
                }
                else if (entry is DocumentSignatureHistoryEntry signature)
                {
                    var updated = await documents!.ReplayAsync(signature, forward, token);
                    applied = updated is not null; if (updated is not null) replayed = updated;
                }
                else if (entry is SharedWorkHistoryEntry sharedWork)
                    applied = await shared!.ChangeAsync(sharedWork.Folder, sharedWork.Changes.Select(x => x with { Present = forward ? x.Present : !x.Present }).ToArray(), token) is not null;
                else if (entry is MessageHistoryEntry message)
                    applied = await messages!.ReplayAsync(message.Receipt, forward ? message.Receipt.WasRead : !message.Receipt.WasRead, token);
                else if (entry is WorkHistoryEntry work)
                {
                    applied = await service.ReplayAsync(work.Changes.Select(x => x with { Present = forward ? x.Present : !x.Present }).ToArray(), token) is not null;
                }
                else throw new InvalidOperationException("Unknown history entry.");
                if (!applied) break;
                from.RemoveAt(from.Count - 1); if (to.Count == Capacity) to.RemoveAt(0); to.Add(replayed); completed++;
            }
            return completed;
        }
        catch (OperationCanceledException) { logger?.LogInformation("Work history cancelled"); throw; }
        catch (Exception error) { logger?.LogError(error, "Work history failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger?.LogInformation("Work history ended: {CompletedCount}; elapsed {ElapsedMs} ms", completed, watch.ElapsedMilliseconds); }
    }
    /// <summary>Clears only in-memory history, including after an uncertain response; never changes documents or memberships.</summary>
    public void Clear() { undo.Clear(); redo.Clear(); }
}
