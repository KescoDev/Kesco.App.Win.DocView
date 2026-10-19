using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Готовые локальные данные печати с точной зафиксированной компоновкой и независимо принадлежащими удержаниями источников.</summary>
/// <remarks>The producer guarantees physical preparation fidelity; a native print adapter must explicitly support
/// this payload. Its presence does not establish driver, UDC, electronic form or archive LogPrint capability.</remarks>
public sealed class FinishedLocalPrint : IPreparedPrint
{
    private readonly FinishedLocalDeliveryArtifacts owned;
    internal FinishedLocalPrint(PrintRequest request, FinishedLocalDeliveryArtifacts owned) { Request = request; this.owned = owned; }
    /// <inheritdoc />
    public PrintRequest Request { get; }
    /// <summary>Упорядоченные готовые файловые дескрипторы, заимствованные до завершения ожидаемой отправки.</summary>
    public ImmutableArray<FinishedLocalDeliveryArtifact> Artifacts => owned.Artifacts;
    /// <inheritdoc />
    public DeliveryIssue PreparationIssue => owned.Issue;
    /// <inheritdoc />
    public ValueTask ReleaseAsync(CancellationToken token) => owned.ReleaseAsync(token);
}

/// <summary>Независимый потребитель Print готовых заимствований сохранения без полномочий Download и подстановки искусственного просмотра.</summary>
public sealed class FinishedLocalPrintPreparation : IPrintPreparation
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly PrintRequest request;
    private readonly ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> bindings;
    private readonly Func<CancellationToken, ValueTask<OutputFactsReadResult>> currentFacts;
    private readonly Func<Guid, CancellationToken, ValueTask<PageFrame>> preview;
    /// <summary>Заимствует интерфейсы реального просмотра и свежих сведений, связывая результаты, уже подготовленные для точного запроса.</summary>
    public FinishedLocalPrintPreparation(ProcessEditingArtifactProvider provider, PrintRequest request,
        IReadOnlyDictionary<Guid, DocumentSaveArtifact> finishedByItem,
        Func<CancellationToken, ValueTask<OutputFactsReadResult>> currentFacts,
        Func<Guid, CancellationToken, ValueTask<PageFrame>> preview)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.request = request ?? throw new ArgumentNullException(nameof(request));
        this.currentFacts = currentFacts ?? throw new ArgumentNullException(nameof(currentFacts));
        this.preview = preview ?? throw new ArgumentNullException(nameof(preview));
        if (!request.IsValid() || request.Form is not null) throw new ArgumentException("Valid local non-form print capture required.");
        bindings = FinishedLocalDeliveryArtifacts.Bind(request.Selection, finishedByItem, OutputTransport.Print);
    }
    /// <inheritdoc />
    public ValueTask<OutputFactsReadResult> ReadFactsAsync(PrintRequest value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ReferenceEquals(value, request) ? currentFacts(token) : ValueTask.FromResult(OutputFactsReadResult.Unavailable());
    }
    /// <inheritdoc />
    public async ValueTask<IPreparedPrint> PrepareAsync(PrintRequest value, CancellationToken token)
    {
        if (!ReferenceEquals(value, request)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        FinishedLocalDeliveryArtifacts.RequireReview(request.Selection, await ReadFactsAsync(value, token).ConfigureAwait(false), true, token);
        return new FinishedLocalPrint(request, await FinishedLocalDeliveryArtifacts.AcquireAsync(provider, bindings, token).ConfigureAwait(false));
    }
    /// <inheritdoc />
    public async ValueTask<PageFrame> PreviewAsync(PrintRequest value, Guid pageId, CancellationToken token)
    {
        if (!ReferenceEquals(value, request) || !request.Selection.Items.Any(item => item.IsSelected && item.Editing is { } graph &&
                graph.Pages.Any(page => page.Id == pageId && page.IsIncluded &&
                    (item.PageChoice == OutputPageChoice.All || item.PageChoice == OutputPageChoice.Selected && item.SelectedPageIds.Contains(page.Id) ||
                     item.PageChoice == OutputPageChoice.Fragment && item.Fragment?.PageId == pageId))))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        FinishedLocalDeliveryArtifacts.RequireReview(request.Selection, await ReadFactsAsync(value, token).ConfigureAwait(false), true, token);
        return await preview(pageId, token).ConfigureAwait(false);
    }
}
