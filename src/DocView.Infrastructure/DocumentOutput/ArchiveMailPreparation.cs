using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Зафиксированный реальный архивный источник Email: независимые права, исходная матрица аудита и удерживаемые готовые файлы с отметками.</summary>
/// <remarks>Borrowed technical/SQL ports; this owner retains every original/partial output and transfer through awaited
/// send or cleanup. One durable audit intent precedes #E preparation; failed/unknown SQL/send is never repeated here.
/// No Download audit, paths in consumer contracts, source mutation, second store or mailbox operation. Current facts
/// are observations, not a server lock. Close must drain DeliveryCoordinator before disposing this owner.</remarks>
public sealed class ArchiveMailPreparation : IMailPreparation, IAsyncDisposable
{
    private sealed record Capture(DocumentImageMetadata Image, DocumentPropertySnapshot Baseline, IEditingArtifactLease Lease);
    private readonly IArchiveMailArtifactAccess artifacts;
    private readonly IDocumentContentReader content;
    private readonly DocumentPropertyService properties;
    private readonly DocumentReleaseAdmission admission;
    private readonly DocumentReadContext origin;
    private readonly FileMailAuditIntentStore audit;
    private readonly int actor;
    private readonly ILogger logger;
    private readonly Dictionary<Guid, Capture> captures = [];
    private readonly List<IEditingArtifactLease> originals = [], outputs = [];
    private readonly List<IArchiveMailFinishedHold> holds = [];
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Guid captureId = Guid.NewGuid();
    private bool closing;
    private ArchiveMailPreparation(IArchiveMailArtifactAccess artifacts, IDocumentContentReader content,
        DocumentPropertyService properties, DocumentReleaseAdmission admission, DocumentReadContext origin,
        FileMailAuditIntentStore audit, int actor, ILogger logger)
    {
        this.artifacts = artifacts; this.content = content; this.properties = properties; this.admission = admission;
        this.origin = origin; this.audit = audit; this.actor = actor; this.logger = logger;
    }
    /// <summary>Точный исходный архивный перечень; признаки выбора могут меняться, идентификаторы источников и страниц — нет.</summary>
    public OutputSelection Selection { get; private set; } = new(OutputTransport.Email, "", []);

    /// <summary>Фиксирует до шестнадцати реальных изображений до составления сообщения без аудита, отметки и отправки.</summary>
    public static async Task<ArchiveMailPreparation> OpenAsync(IArchiveMailArtifactAccess artifacts,
        IDocumentContentReader content, DocumentPropertyService properties, DocumentReleaseAdmission admission,
        DocumentReadContext origin, ImmutableArray<DocumentImageMetadata> images, FileMailAuditIntentStore audit,
        int actor, CancellationToken token, ILogger<ArchiveMailPreparation>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(artifacts); ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(properties); ArgumentNullException.ThrowIfNull(admission); ArgumentNullException.ThrowIfNull(audit);
        if (actor <= 0 || origin is null or SimulatorDocumentContext || images.IsDefaultOrEmpty || images.Length > 16 ||
            images.Any(image => image is null || image.ImageId <= 0 || image.DocumentId <= 0) ||
            images.Select(image => image.ImageId).Distinct().Count() != images.Length)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var owner = new ArchiveMailPreparation(artifacts, content, properties, admission, origin, audit, actor,
            logger ?? NullLogger<ArchiveMailPreparation>.Instance);
        using var correlation = DiagnosticOperationScope.Begin(owner.logger, owner.captureId);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(1));
        owner.Stage(owner.captureId, NativeOutputDiagnosticStep.CaptureSource);
        try
        {
            var selected = ImmutableArray.CreateBuilder<OutputSelectionItem>();
            foreach (var image in images)
            {
                var before = await properties.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
                var current = await content.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
                var after = await properties.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
                var rights = await admission.ReadRightsAsync(image.DocumentId, deadline.Token).ConfigureAwait(false);
                if (before is null || after is null || after.ActorId != actor || !before.HasSameRevision(after) || current is null ||
                    current.Images.SingleOrDefault(value => value.ImageId == image.ImageId) != image || !rights.Succeeded || !rights.Value!.CanEmail)
                    throw new DeliveryRefusalException(DeliveryIssue.Denied);
                var lease = await artifacts.OpenSourceAsync(new(origin, image, after), deadline.Token).ConfigureAwait(false);
                owner.originals.Add(lease);
                if (lease.Bytes != image.Bytes || lease.NativePages.Length != image.Pages ||
                    !await artifacts.IsCacheSourceCurrentAsync(lease, deadline.Token).ConfigureAwait(false))
                    throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                var final = await properties.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
                if (final is null || !after.HasSameRevision(final)) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                var pages = lease.NativePages.Select((geometry, index) => new EditingPage(Guid.NewGuid(), lease.Id, index,
                    geometry, new(0), geometry.Bounds)).ToImmutableArray();
                var facts = new OutputItemFacts(Guid.NewGuid(), new ArchiveOutputSource(image.DocumentId, image.ImageId),
                    Guid.NewGuid(), 0, true, new(false, true, false), new(false, true, false));
                owner.captures.Add(facts.ItemId, new(image, after, lease));
                try { NativeOutputDiagnosticEvents.Captured(owner.logger, owner.captureId, facts.ItemId, image.DocumentId, image.ImageId); } catch { }
                selected.Add(new(facts, true, new(after.Values.Name, null, true,
                    LocalImageDiskOutput.AutomaticName(after.Values.Name), current.MainImageId == image.ImageId, 0, image.Format.ToLowerInvariant()),
                    OutputContentKind.Paged, new(0, pages, lease.PreferredOutput, false, false, false, false),
                    [new(lease.Id, pages.Length)], OutputPageChoice.All, []));
            }
            owner.Selection = new(OutputTransport.Email, "", selected.ToImmutable()); return owner;
        }
        catch (Exception error)
        { owner.Failure(owner.captureId, NativeOutputDiagnosticStep.CaptureSource, error); await owner.DisposeAsync().ConfigureAwait(false); throw; }
    }

    private bool Matches(MailDraft draft) => !closing && draft is not null && draft.ActorId == actor &&
        draft.Attachments is { Transport: OutputTransport.Email } selection && !selection.Items.IsDefault &&
        selection.Items.Length == Selection.Items.Length && selection.Items.Zip(Selection.Items).All(pair =>
            pair.First is not null && pair.First with { IsSelected = pair.Second.IsSelected } == pair.Second);

    /// <inheritdoc />
    public async ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token)
    {
        if (!Matches(draft)) return OutputFactsReadResult.Unavailable();
        using var correlation = DiagnosticOperationScope.Begin(logger, draft.IntentId);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        Stage(draft.IntentId, NativeOutputDiagnosticStep.CurrentFacts);
        try
        {
            var results = ImmutableArray.CreateBuilder<OutputItemFacts>();
            foreach (var item in draft.Attachments.Items.Where(item => item.IsSelected))
            {
                var captured = captures[item.CapturedFacts.ItemId];
                var current = await content.ReadAsync(origin, captured.Image.DocumentId, deadline.Token).ConfigureAwait(false);
                var fresh = await properties.ReadAsync(origin, captured.Image.DocumentId, deadline.Token).ConfigureAwait(false);
                var rights = await admission.ReadRightsAsync(captured.Image.DocumentId, deadline.Token).ConfigureAwait(false);
                if (fresh is null || fresh.ActorId != actor || !rights.Succeeded) return OutputFactsReadResult.Unavailable();
                bool available = captured.Baseline.HasSameRevision(fresh) && current?.Images.SingleOrDefault(image => image.ImageId == captured.Image.ImageId) == captured.Image &&
                    await artifacts.IsCacheSourceCurrentAsync(captured.Lease, deadline.Token).ConfigureAwait(false);
                results.Add(item.CapturedFacts with
                {
                    Available = available,
                    Rights = new(rights.Value!.CanDownload, rights.Value.CanEmail, rights.Value.CanPrint)
                });
            }
            return OutputFactsReadResult.Completed(results.ToImmutable());
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return OutputFactsReadResult.TimedOut(); }
        catch (Exception error) { Failure(draft.IntentId, NativeOutputDiagnosticStep.CurrentFacts, error); return OutputFactsReadResult.Unavailable(); }
    }

    private async ValueTask<OutputPlan> ReviewAsync(MailDraft draft, CancellationToken token) =>
        FinishedLocalDeliveryArtifacts.RequireReview(draft.Attachments, await ReadFactsAsync(draft, token).ConfigureAwait(false), false, token).Plan!;

    /// <inheritdoc />
    public async ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token)
    {
        if (request is null || !request.Draft.IsValid() || !Matches(request.Draft)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var correlation = DiagnosticOperationScope.Begin(logger, request.Draft.IntentId);
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            var plan = await ReviewAsync(request.Draft, deadline.Token).ConfigureAwait(false);
            // План строится заново из точного неизменяемого снимка окна; подменённые подготовленные имена, страницы и аннотации отклоняются.
            if (System.Text.Json.JsonSerializer.Serialize(plan) != System.Text.Json.JsonSerializer.Serialize(request.Plan))
                throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            Stage(request.Draft.IntentId, NativeOutputDiagnosticStep.ReleaseAudit);
            var rows = await audit.CreateAsync(request, deadline.Token).ConfigureAwait(false);
            var bindings = ImmutableArray.CreateBuilder<(Guid, DocumentSaveArtifact)>();
            foreach (var item in plan.Items)
            {
                await ReviewAsync(request.Draft, deadline.Token).ConfigureAwait(false);
                var captured = captures[item.ReviewedFacts.ItemId];
                // Прежнее приложение перезаписывает attachment.LogId для каждого получателя: строка последнего получателя помечает вложение.
                int logId = rows.Where(row => row.ItemId == item.ReviewedFacts.ItemId).OrderBy(row => row.RecipientIndex).Last().LogEmailId;
                try
                {
                    NativeOutputDiagnosticEvents.MailAudit(logger, request.Draft.IntentId, item.ReviewedFacts.ItemId,
                    logId, request.Draft.Recipients.Length);
                }
                catch { }
                Stage(request.Draft.IntentId, NativeOutputDiagnosticStep.MarkedOutput);
                var graph = new DocumentEditingSnapshot(item.ReviewedFacts.EditingRevision, item.Pages, item.Format!.Value,
                    false, false, false, false, item.Annotations);
                var output = await artifacts.PrepareMarkedNativeOutputAsync(graph, [captured.Lease],
                    new(logId, captured.Image.ImageId, actor, "E"), deadline.Token).ConfigureAwait(false);
                outputs.Add(output);
                bindings.Add((item.ReviewedFacts.ItemId, new(output.Id, output.PreferredOutput, output.NativePages.Length, output.Bytes, output.Sha256)));
            }
            await ReviewAsync(request.Draft, deadline.Token).ConfigureAwait(false);
            var hold = await artifacts.AcquireMailFinishedAsync(bindings.ToImmutable(), deadline.Token).ConfigureAwait(false);
            holds.Add(hold); return new Prepared(request, hold);
        }
        catch (Exception error) { Failure(request.Draft.IntentId, NativeOutputDiagnosticStep.MarkedOutput, error); throw; }
        finally { gate.Release(); }
    }

    private sealed class Prepared(MailPreparationRequest request, IArchiveMailFinishedHold hold) : IPreparedMail
    {
        public MailPreparationRequest Preparation => request;
        public DeliveryIssue PreparationIssue => hold.Issue;
        public ImmutableArray<MailAttachmentRead> Attachments { get; } = hold.Artifacts.Select(item =>
            new MailAttachmentRead(item.ItemId, item.Content, item.Length, item.ContentType)).ToImmutableArray();
        public ValueTask ReleaseAsync(CancellationToken token) => hold.ReleaseAsync(token);
    }

    /// <summary>Дожидается и освобождает исходные, частичные и готовые удержания; неудачная очистка сохраняет того же владельца для повтора.</summary>
    public async ValueTask DisposeAsync()
    {
        closing = true;
        using var correlation = DiagnosticOperationScope.Begin(logger, captureId);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6)); await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            bool failed = false;
            foreach (var hold in holds.ToArray())
                try { await hold.ReleaseAsync(deadline.Token).ConfigureAwait(false); holds.Remove(hold); } catch (Exception error) { Failure(captureId, NativeOutputDiagnosticStep.Close, error); failed = true; }
            // Не удаляем готовые байты, пока хотя бы один транспорт ещё не завершил их заимствованное использование.
            if (failed) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
            foreach (var lease in outputs.Concat(originals).ToArray())
                try { await lease.DisposeAsync().ConfigureAwait(false); outputs.Remove(lease); originals.Remove(lease); }
                catch (Exception error) { Failure(captureId, NativeOutputDiagnosticStep.Close, error); failed = true; }
            if (failed) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
        }
        finally { gate.Release(); }
    }
    private void Stage(Guid id, NativeOutputDiagnosticStep step) { try { NativeOutputDiagnosticEvents.Stage(logger, id, step); } catch { } }
    private void Failure(Guid id, NativeOutputDiagnosticStep step, Exception error)
    {
        try
        {
            if (error is DeliveryRefusalException refusal) NativeOutputDiagnosticEvents.Refused(logger, id, step, refusal.Issue);
            else if (error is OperationCanceledException) NativeOutputDiagnosticEvents.Refused(logger, id, step, DeliveryIssue.Cancelled);
            else NativeOutputDiagnosticEvents.Failed(logger, id, step, error.GetType().Name, error);
        }
        catch { }
    }
}
