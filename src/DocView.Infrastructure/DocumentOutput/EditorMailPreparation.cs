using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Исходный аудит Email и готовые байты с отметкой #E текущего зафиксированного редактора, а не повторное чтение архива.</summary>
/// <remarks>Original image IDs are retained for LogEmail and UID correlation only. Source ownership/authority
/// remains in EditorOutputFactsOwner; independent Email checks repeat before/after preparation and send.
/// One owned output/finished-hold list drains before capture disposal. Unknown audit/send is never replayed.</remarks>
public sealed class EditorMailPreparation(EditorOutputFactsOwner capture, IArchiveMailArtifactAccess artifacts,
    FileMailAuditIntentStore audit, ILogger? logger = null) : IMailPreparation, IAsyncDisposable
{
    private readonly ILogger log = logger ?? NullLogger.Instance;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly List<IEditingArtifactLease> outputs = [];
    private readonly List<IArchiveMailFinishedHold> holds = [];
    private readonly HashSet<Guid> attempted = [];
    private volatile bool closing;
    /// <summary>Фактический выбор готового результата редактора; закрытый путь и получение исходного файла не попадают в интерфейс.</summary>
    public OutputSelection Selection => capture.Selection;
    /// <inheritdoc />
    public ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token) =>
        !closing && draft is not null && draft.ActorId == capture.Source.Baseline.Properties.ActorId && capture.Matches(draft.Attachments)
            ? capture.ReadFactsAsync(token) : ValueTask.FromResult(OutputFactsReadResult.Unavailable());
    private async ValueTask<OutputPlan> ReviewAsync(MailDraft draft, CancellationToken token) =>
        FinishedLocalDeliveryArtifacts.RequireReview(draft.Attachments, await ReadFactsAsync(draft, token).ConfigureAwait(false), false, token).Plan!;
    /// <inheritdoc />
    public async ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token)
    {
        if (request is null || !request.Draft.IsValid() || !capture.Matches(request.Draft.Attachments)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        using var scope = DiagnosticOperationScope.Begin(log, request.Draft.IntentId);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            var plan = await ReviewAsync(request.Draft, deadline.Token).ConfigureAwait(false);
            if (System.Text.Json.JsonSerializer.Serialize(plan) != System.Text.Json.JsonSerializer.Serialize(request.Plan) ||
                attempted.Contains(request.Draft.IntentId)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            if (attempted.Count >= 128) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            attempted.Add(request.Draft.IntentId);
            try { NativeOutputDiagnosticEvents.Stage(log, request.Draft.IntentId, NativeOutputDiagnosticStep.ReleaseAudit); } catch { }
            var rows = await audit.CreateAsync(request, deadline.Token).ConfigureAwait(false);
            var item = plan.Items.Single();
            int logId = rows.Where(row => row.ItemId == item.ReviewedFacts.ItemId).OrderBy(row => row.RecipientIndex).Last().LogEmailId;
            try { NativeOutputDiagnosticEvents.MailAudit(log, request.Draft.IntentId, item.ReviewedFacts.ItemId, logId, request.Draft.Recipients.Length); } catch { }
            await ReviewAsync(request.Draft, deadline.Token).ConfigureAwait(false);
            var graph = new DocumentEditingSnapshot(item.ReviewedFacts.EditingRevision, item.Pages, item.Format!.Value,
                false, false, false, false, item.Annotations);
            var finished = await artifacts.PrepareMarkedNativeOutputAsync(graph, [capture.Artifact],
                new(logId, capture.Source.Baseline.Image.ImageId, request.Draft.ActorId, "E"), deadline.Token).ConfigureAwait(false);
            outputs.Add(finished);
            await ReviewAsync(request.Draft, deadline.Token).ConfigureAwait(false);
            var hold = await artifacts.AcquireMailFinishedAsync([(item.ReviewedFacts.ItemId,
                new(finished.Id, finished.PreferredOutput, finished.NativePages.Length, finished.Bytes, finished.Sha256))], deadline.Token).ConfigureAwait(false);
            holds.Add(hold); return new Prepared(request, hold);
        }
        catch (Exception error)
        {
            try { NativeOutputDiagnosticEvents.Failed(log, request.Draft.IntentId, NativeOutputDiagnosticStep.MarkedOutput, error.GetType().Name, error); } catch { }
            throw;
        }
        finally { gate.Release(); }
    }
    private sealed class Prepared(MailPreparationRequest request, IArchiveMailFinishedHold hold) : IPreparedMail
    {
        public MailPreparationRequest Preparation => request;
        public DeliveryIssue PreparationIssue => hold.Issue;
        public ImmutableArray<MailAttachmentRead> Attachments { get; } = hold.Artifacts.Select(item => new MailAttachmentRead(item.ItemId, item.Content, item.Length, item.ContentType)).ToImmutableArray();
        public ValueTask ReleaseAsync(CancellationToken token) => hold.ReleaseAsync(token);
    }
    /// <summary>Освобождает транспортные удержания до результатов с отметками и неизменного владельца редактора; аудит и подготовку не повторяет.</summary>
    public async ValueTask DisposeAsync()
    {
        closing = true; using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            foreach (var hold in holds.ToArray()) { await hold.ReleaseAsync(deadline.Token).ConfigureAwait(false); holds.Remove(hold); }
            foreach (var output in outputs.ToArray()) { await output.DisposeAsync().ConfigureAwait(false); outputs.Remove(output); }
            await capture.DisposeAsync().ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }
}
