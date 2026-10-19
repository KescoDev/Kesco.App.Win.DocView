using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Rechecks actual source and current operator without synthesizing WorkDocument rows.</summary>
public sealed class MessageDocumentSelectionController(MessageComposeService compose,
    Func<DocumentReadContext, int, CancellationToken, Task<DocumentDetails?>> read)
{
    /// <summary>Finite source admission; message store still rechecks SID/document/recipients at its original write boundary.</summary>
    public async Task<bool> AuthorizeAsync(CapturedMessageDocumentSelection capture, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var context = await compose.LoadAsync(capture.DocumentIds, deadline.Token).ConfigureAwait(false);
        if (context?.CurrentEmployeeId != capture.ActorId) return false;
        foreach (int id in capture.DocumentIds)
        {
            var details = await read(capture.Context, id, deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested(); if (details?.DocumentId != id) return false;
        }
        return true;
    }
}
