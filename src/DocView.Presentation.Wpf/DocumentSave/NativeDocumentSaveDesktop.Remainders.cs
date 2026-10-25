using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop : IDocumentSaveRemainderCopyHost, IDocumentSaveRemainderReplacementInteraction
{
    private DocumentSaveRemainderWindow? remainderWindow;
    private Window? remainderOwner;
    private Guid remainderFirstOperation;
    private DocumentSaveRemainderReplacement? remainderReplacement;
    private readonly List<DocumentDetachedCopyWindow> remainderCopies = [];

    private async Task ShowRemainderAsync(Window owner, Guid id, CancellationToken token, DocumentSaveResult? aborted = null)
    {
        if (remainderWindow is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        remainderReplacement = null; remainderFirstOperation = Guid.Empty;
        if (aborted is null)
        {
            var retained = await remainders!.ReadConfirmedAsync(id, token);
            var content = new SqlDocumentContentReader(database, Environment.MachineName);
            var access = new DocumentEditingAccessService(new(new SqlDocumentPropertyStore(database), logging.CreateLogger<DocumentPropertyService>()),
                content, logging.CreateLogger<DocumentEditingAccessService>());
            remainderReplacement = new(retained.Source.Baseline.Origin, remainders, access, boundary!, saves!, editing.Owners, content);
        }
        remainderFirstOperation = id;
        var model = new DocumentSaveRemainderViewModel(id, remainders!, logging.CreateLogger<DocumentSaveRemainderViewModel>(),
            this, remainderReplacement, remainderReplacement is null ? null : this, firstObservation: aborted);
        DocumentSaveRemainderWindow? window = null;
        remainderOwner = owner;
        try
        {
            window = new(model, logging) { Owner = owner }; remainderWindow = window;
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
        }
        finally
        {
            if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync();
            remainderWindow = null; remainderOwner = null; remainderReplacement = null; remainderFirstOperation = Guid.Empty;
        }
    }

    public bool CanCompleteSecond => !disposed && !queueStopped && remainderWindow is { IsVisible: true } && remainderReplacement is not null;

    public async Task<bool> ConfirmAsync(DocumentSaveRemainderReplacementReview review, CancellationToken token)
    {
        if (!CanCompleteSecond || review.Remainder.FirstOperationId != remainderFirstOperation || review.Request.DestinationOrigin is SimulatorDocumentContext)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var window = new DocumentSaveRemainderConfirmationWindow(review) { Owner = remainderWindow };
        try { await OwnedWindowRequest.ObserveAsync(window, window.ReviewAsync(), token); return window.Accepted; }
        finally { await window.CloseOwnedAsync(); }
    }

    public async Task CompleteSecondAsync(DocumentSaveResult original, CancellationToken token)
    {
        var pinned = remainderReplacement?.LastObserved(remainderFirstOperation);
        if (!CanCompleteSecond || pinned is null || pinned.OperationId != original.OperationId || pinned.Identities != original.Identities ||
            original.Backend != DocumentSaveBackend.NativeArchive || original.OperationId == remainderFirstOperation)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var entry = await journal!.ReadAsync(original.OperationId, token);
        if (entry is null || entry.ActorId != actorId || entry.Backend != DocumentSaveBackend.NativeArchive || entry.Mode != DocumentSaveMode.ReplaceImage)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        DocumentSaveRecoveryWindow? window = null;
        var interaction = new DocumentSaveCompletionInteraction(remainderWindow!.Dispatcher,
            () => window ?? throw new InvalidOperationException("Remainder completion view unavailable."));
        var model = new DocumentSaveCompletionViewModel(original.OperationId, saves!, interaction,
            logging.CreateLogger<DocumentSaveCompletionViewModel>(), original);
        try
        {
            window = new(model, logging) { Owner = remainderWindow };
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
        }
        finally { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
    }

    public async Task<bool> OpenAsync(DocumentDetachedCopy copy, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed || queueStopped || remainderOwner is null || remainderCopies.Count >= 8 ||
            !remainders!.PendingOperationIds.Contains(copy.FirstOperationId))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        var model = new DocumentDetachedCopyViewModel(copy, logging.CreateLogger<DocumentDetachedCopyViewModel>());
        DocumentDetachedCopyWindow? window = null; bool transferred = false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(3));
        try
        {
            window = new(model, logging) { Owner = remainderOwner }; remainderCopies.Add(window);
            var captured = window; window.Closed += (_, _) => remainderCopies.Remove(captured);
            await OwnedWindowRequest.ObserveAsync(window, window.ShowReadyAsync(), deadline.Token);
            deadline.Token.ThrowIfCancellationRequested(); model.AcceptOwnership(); transferred = true; return true;
        }
        finally
        {
            if (!transferred) { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
        }
    }

    private async Task CloseRemainderWindowsAsync()
    {
        if (remainderWindow is not null) { await remainderWindow.CloseOwnedAsync(); remainderWindow = null; }
        foreach (var window in remainderCopies.ToArray()) await window.CloseOwnedAsync();
        remainderOwner = null;
    }
}
