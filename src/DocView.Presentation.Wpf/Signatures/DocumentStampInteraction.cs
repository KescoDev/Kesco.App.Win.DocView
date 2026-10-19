using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Ограниченные собственные выбор WPF и встроенные адаптеры указателя для переносимого размещения штампа на чистом изображении.</summary>
/// <remarks>Borrowed surface/runtime services outlive this interaction. Each child request has a two-minute
/// deadline, owns its local model, and drains actual closure before returning. No signature/DB writes here.</remarks>
internal sealed class DocumentStampInteraction(Window owner, DocumentContentSurface surface, DocumentStampCatalogService catalog,
    DocumentStampPlacementService placement, ILoggerFactory logging) : IDocumentStampInteraction
{
    /// <inheritdoc />
    public async Task<DocumentStampPlacementDraft?> ChooseAsync(DocumentSignatureSnapshot baseline, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var model = new DocumentStampChoiceViewModel(baseline, catalog, placement, logging.CreateLogger<DocumentStampChoiceViewModel>());
        await using var owned = model;
        var window = new DocumentStampChoiceWindow(model, logging.CreateLogger<DocumentStampChoiceWindow>()) { Owner = owner };
        var shown = window.PickAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, linked.Token); return await shown;
    }
    /// <inheritdoc />
    public async Task<DocumentStampPlacementProposal?> PlaceAsync(DocumentStampPlacementDraft draft, DocumentStampPageReview page,
        DocumentStampTarget target, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var model = new DocumentStampPlacementViewModel(draft, page, target.Frame, logging.CreateLogger<DocumentStampPlacementViewModel>());
        return await surface.PlaceStampAsync(model, target.Frame, linked.Token);
    }
}
