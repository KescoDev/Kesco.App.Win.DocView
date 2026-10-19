using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимая от среды передача от редактора свойств к просмотру с выбором реально сохранённого электронного варианта при одном зафиксированном идентификаторе просмотра.</summary>
/// <remarks>The form ViewModel owns/serializes/awaits these tasks. Fresh details and content reads preserve the origin;
/// navigation changes cancel the handoff instead of replacing another card. No SQL, browser, dispatcher, save or work
/// insertion occurs here. The owner supplies the normal B10 authorized detail port; all I/O propagates cancellation.</remarks>
public sealed class ElectronicFormPreviewService(PreviewViewModel preview, DocumentReadContext context, int documentId,
    Func<DocumentReadContext, int, CancellationToken, Task<DocumentDetails?>> readDetails, ILogger<ElectronicFormPreviewService> logger)
{
    /// <summary>Обновляет реальные варианты и выбирает только присутствующий электронный ключ без вымышленной формы.</summary>
    public async Task SelectExistingAsync(int requestedDocumentId, CancellationToken token)
    {
        if (requestedDocumentId != documentId || !Matches()) throw new DocumentContentException("Выбранный документ изменился. Откройте форму заново.");
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "EForm.SelectPersisted", ["DocumentId"] = documentId });
        logger.LogInformation("Persisted electronic preview handoff started");
        try
        {
            var details = await readDetails(context, documentId, token); token.ThrowIfCancellationRequested();
            if (!Matches()) throw new DocumentContentException("Выбранный документ изменился. Откройте форму заново.");
            if (details is null) { preview.Clear(); throw new DocumentContentException("Документ или права недоступны."); }
            await preview.RefreshContextAsync(context, details, token); token.ThrowIfCancellationRequested();
            if (!Matches() || !preview.Variants.Any(x => x.Key == new DocumentContentKey(ContentVariantKind.ElectronicData, documentId)))
                throw new DocumentContentException("Сохранённая электронная форма недоступна. Обновите документ.");
            await preview.SelectVariantAsync(new(ContentVariantKind.ElectronicData, documentId), token); token.ThrowIfCancellationRequested();
            if (!Matches() || preview.SelectedVariant != new DocumentContentKey(ContentVariantKind.ElectronicData, documentId))
                throw new DocumentContentException("Переключение на электронную форму не завершено.");
            outcome = "Selected";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        finally { logger.LogInformation("Persisted electronic preview handoff ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
    private bool Matches() => preview.ContentContext == context && preview.ContentDocumentId == documentId;
}
