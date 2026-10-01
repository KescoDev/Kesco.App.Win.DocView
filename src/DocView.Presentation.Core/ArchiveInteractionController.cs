using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Immutable navigation context retained while the independently owned message editor is open.</summary>
public sealed record ArchiveSendContext(WorkFolderKey Source, IReadOnlyList<int> Documents, int? NextDocumentId);

/// <summary>Coordinates archive actions that span a child editor or the shared undo/redo history.</summary>
/// <remarks>
/// The archive View forwards captured row identities and owns child-window lifetime. This controller owns
/// pre-compose reading and post-action navigation, so another UI reuses the same workflow. Call and await
/// methods on the presentation context; do not overlap actions. ReadMarks/history own their bounded queues
/// and cancellation; the archive owner cancels/drains them at shutdown. No dispatcher or window is required.
/// </remarks>
public sealed class ArchiveInteractionController(ArchiveViewModel archive)
{
    /// <summary>Captures source and successor before the legacy pre-compose read action can replace list rows.</summary>
    /// <remarks>Only current-page rows are accepted. Read errors retain the existing controller status;
    /// as in the original workflow, a completed read attempt does not prevent opening the composer.</remarks>
    public async Task<ArchiveSendContext> PrepareSendAsync(IReadOnlyList<WorkDocument> selection)
    {
        var source = archive.SelectedFolder?.Key ?? throw new InvalidOperationException("No selected folder.");
        var selected = selection.Where(archive.Documents.Contains).ToArray();
        var ids = selected.Select(x => x.DocumentId).Distinct().ToArray();
        if (ids.Length is 0 or > 100) throw new ArgumentException("Select between one and 100 current documents.", nameof(selection));
        int index = ids.Length == 1 ? archive.Documents.ToList().FindIndex(d => d.DocumentId == ids[0]) : -1;
        int? next = index >= 0 && index + 1 < archive.Documents.Count ? archive.Documents[index + 1].DocumentId : null;
        var context = new ArchiveSendContext(source, Array.AsReadOnly(ids), next);
        if (selected.Any(x => !x.IsRead) && archive.ReadMarks is { } marks) await marks.MarkAsync(selected, true);
        return context;
    }

    /// <summary>Reconciles attempted sends; advances only after confirmed delivery without removing work.</summary>
    /// <remarks>The View calls this after draining the editor, while the archive is still open.
    /// The archive read controller protects user navigation against delayed reconciliation results.</remarks>
    public Task CompleteSendAsync(ArchiveSendContext context, MessageSendController editor) =>
        editor.RequiresOwnerRefresh
            ? archive.ReconcileSendAsync(context.Source, context.Documents.Count == 1 ? context.Documents[0] : null,
                context.NextDocumentId, ShouldAdvance(editor.Result, editor.GoToNext))
            : Task.CompletedTask;

    /// <summary>Shared navigation rule: partial, failed and work-removing sends never advance to the successor.</summary>
    public static bool ShouldAdvance(MessageSendResult? result, bool goToNext) =>
        result is { Status: MessageSendStatus.Completed, WorkRemoval: null } && goToNext;

    /// <summary>Replays selected history and chooses the smallest authoritative refresh for its side effects.</summary>
    /// <remarks>The View supplies its still-open predicate solely to prevent UI refresh during shutdown;
    /// classification of message versus placement effects remains independent of the concrete UI.</remarks>
    public async Task ReplayHistoryAsync(WorkHistoryController history, bool forward, int count, Func<bool> isOpen)
    {
        bool messagesOnly = (forward ? history.Redo : history.Undo).Take(count).All(e => e is MessageHistoryEntry);
        await history.ReplayAsync(forward, count);
        if (!isOpen()) return;
        if (messagesOnly) await archive.ReconcileReadAsync(); else await archive.RefreshAsync();
    }
}
