using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Повторно проверяет фактический источник и текущего оператора без создания вымышленных строк WorkDocument.</summary>
public sealed class MessageDocumentSelectionController(MessageComposeService compose,
    Func<DocumentReadContext, int, CancellationToken, Task<DocumentDetails?>> read)
{
    /// <summary>Ограниченный допуск источника; хранилище сообщений повторно проверяет SID, документ и получателей на исходной границе записи.</summary>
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
