using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Точная связь локального готового артефакта почтового потребителя с независимыми текущими сведениями Email.</summary>
/// <remarks>Trusted composition has prepared the draft's exact pages/options and retains its output leases.
/// This adapter performs no audit, rendering, native EWS or archive fallback. Each borrow transfers the existing
/// read handle and provider hold into the consumer; the transport never reopens a user path.</remarks>
public sealed class FinishedLocalMailPreparation : IMailPreparation
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly MailDraft draft;
    private readonly ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> bindings;
    private readonly Func<CancellationToken, ValueTask<OutputFactsReadResult>> currentFacts;
    /// <summary>Связывает неизменные исходные данные и готовые метаданные без получения системных ресурсов.</summary>
    public FinishedLocalMailPreparation(ProcessEditingArtifactProvider provider, MailDraft draft,
        IReadOnlyDictionary<Guid, DocumentSaveArtifact> finishedByItem,
        Func<CancellationToken, ValueTask<OutputFactsReadResult>> currentFacts)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.draft = draft ?? throw new ArgumentNullException(nameof(draft));
        this.currentFacts = currentFacts ?? throw new ArgumentNullException(nameof(currentFacts));
        if (!draft.IsValid()) throw new ArgumentException("Valid captured mail draft required.");
        bindings = FinishedLocalDeliveryArtifacts.Bind(draft.Attachments, finishedByItem, OutputTransport.Email);
    }
    /// <inheritdoc />
    public ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ReferenceEquals(value, draft) ? currentFacts(token) : ValueTask.FromResult(OutputFactsReadResult.Unavailable());
    }
    /// <inheritdoc />
    public async ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token)
    {
        if (request is null || !ReferenceEquals(request.Draft, draft) || request.Plan.Transport != OutputTransport.Email ||
            !request.Plan.Items.Select(item => item.ReviewedFacts.ItemId).SequenceEqual(bindings.Select(item => item.Item)))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var reviewed = FinishedLocalDeliveryArtifacts.RequireReview(draft.Attachments, await ReadFactsAsync(draft, token).ConfigureAwait(false), false, token).Plan!;
        if (request.Plan.RawReason != reviewed.RawReason || request.Plan.Items.Zip(reviewed.Items).Any(pair =>
                pair.First.ReviewedFacts != pair.Second.ReviewedFacts || pair.First.Name != pair.Second.Name ||
                pair.First.LogicalFileName != pair.Second.LogicalFileName || pair.First.Format != pair.Second.Format ||
                pair.First.ContentKind != pair.Second.ContentKind || pair.First.PageChoice != pair.Second.PageChoice || pair.First.Fragment != pair.Second.Fragment ||
                !pair.First.Pages.SequenceEqual(pair.Second.Pages) || !pair.First.Artifacts.SequenceEqual(pair.Second.Artifacts) ||
                pair.First.Annotations.Count != pair.Second.Annotations.Count || pair.First.Annotations.Any(entry =>
                    !pair.Second.Annotations.TryGetValue(entry.Key, out var annotations) || entry.Value != annotations)))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        return new Prepared(request, await FinishedLocalDeliveryArtifacts.AcquireAsync(provider, bindings, token).ConfigureAwait(false));
    }
    private sealed class Prepared(MailPreparationRequest request, FinishedLocalDeliveryArtifacts owned) : IPreparedMail
    {
        public MailPreparationRequest Preparation => request;
        public DeliveryIssue PreparationIssue => owned.Issue;
        public ImmutableArray<MailAttachmentRead> Attachments { get; } = owned.Artifacts.Select(item =>
            new MailAttachmentRead(item.ItemId, item.Content, item.Length, item.ContentType)).ToImmutableArray();
        public ValueTask ReleaseAsync(CancellationToken token) => owned.ReleaseAsync(token);
    }
}
