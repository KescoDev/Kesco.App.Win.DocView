using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Собственные окна подписания и удаления и обычная явная передача редактору сообщения без скрытой отправки и записи подписей.</summary>
internal sealed class DocumentSignatureInteractions(Func<Window> owner, SignaturePreferencesService preferences,
    Func<int, string, CancellationToken, Task> openMessage, ILoggerFactory logging) : IDocumentSignatureInteraction
{
    /// <inheritdoc />
    public async Task<DocumentSignatureIntent?> ChooseAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureKind kind, CancellationToken token)
    {
        bool messageDefault = await preferences.ReadAsync(token); token.ThrowIfCancellationRequested();
        var window = new SignatureEmployeeChoiceWindow(new(snapshot, kind, messageDefault, preferences, logging.CreateLogger<SignatureEmployeeChoiceViewModel>())) { Owner = owner() };
        var shown = window.PickAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token); return await shown;
    }
    /// <inheritdoc />
    public async Task<DocumentSignatureRemovalChoice> ConfirmRemoveAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureRow row, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var window = new DocumentSignatureRemovalWindow(snapshot, row) { Owner = owner() };
        var shown = window.AskAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token); return await shown;
    }
    /// <inheritdoc />
    public Task OpenMessageAsync(int documentId, string text, CancellationToken token) => openMessage(documentId, text, token);
}
