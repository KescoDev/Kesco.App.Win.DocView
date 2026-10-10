using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop : IDocumentSaveRemainderCopyHost
{
    private DocumentSaveRemainderWindow? remainderWindow;
    private Window? remainderOwner;
    private readonly List<DocumentDetachedCopyWindow> remainderCopies = [];

    private async Task ShowRemainderAsync(Window owner, Guid id, CancellationToken token, DocumentSaveResult? aborted = null)
    {
        if (remainderWindow is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        var model = new DocumentSaveRemainderViewModel(id, remainders!, logging.CreateLogger<DocumentSaveRemainderViewModel>(),
            this, firstObservation: aborted);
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
            remainderWindow = null; remainderOwner = null;
        }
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
