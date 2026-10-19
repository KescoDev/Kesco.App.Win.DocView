using System.Collections.Immutable;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Один фактический источник папки факсов существующего почтового потребителя с независимыми текущими полномочиями Email несохранённого документа.</summary>
/// <remarks>The original incoming read is borrowed only during capture. The existing imaging provider owns its immutable
/// snapshot and finished output; no archive identity/audit/mark, second artifact store, pathname reopen or original
/// deletion is introduced. Original fax/mail metadata is protected before send. Close follows delivery drain and retains
/// failed leases for explicit retry. Fresh source/rights observations are not a server claim or CAS.</remarks>
public sealed class NativeFaxMailPreparation(ProcessEditingArtifactProvider provider, IFaxWorkspaceStore workspace,
    FileMailAuditIntentStore intents, int actor, FaxSummary captured, ILogger<NativeFaxMailPreparation> logger) : IMailPreparation, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly List<IEditingArtifactLease> outputs = [];
    private readonly List<IArchiveMailFinishedHold> holds = [];
    private IEditingArtifactLease? snapshot;
    private bool closing;
    private readonly Guid captureId = Guid.NewGuid();
    /// <summary>Точный зарегистрированный выбор FaxFolder; пуст до успешной инициализации фактического удерживаемого файла.</summary>
    public OutputSelection Selection { get; private set; } = new(OutputTransport.Email, "", []);

    /// <summary>Фиксирует фактический удерживаемый файл факса в существующем ограниченном поставщике со свежими строкой и правами до и после.</summary>
    public async Task InitializeAsync(IIncomingFileRead original, CancellationToken token)
    {
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        using var scope = DiagnosticOperationScope.Begin(logger, captureId);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            if (closing || snapshot is not null || actor <= 0 || captured.Id <= 0 || captured.Version == Guid.Empty ||
                !captured.Rights.Read || !captured.Rights.MailResend || original.Content is not FileStream { CanRead: true, CanWrite: false, CanSeek: true } stream ||
                original.File.RelativeName != captured.FileName || NativeSourceFormat.FromPath(captured.FileName) is not ("TIF" or "PDF") || original.File.Length <= 0)
                throw new DeliveryRefusalException(DeliveryIssue.Denied);
            await RequireCurrentAsync(deadline.Token).ConfigureAwait(false);
            using var registration = provider.RegisterHeldImport(stream, NativeSourceFormat.FromPath(captured.FileName)!);
            snapshot = await provider.OpenImportAsync(registration.Selection, deadline.Token).ConfigureAwait(false);
            if (snapshot.Bytes != original.File.Length) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            await RequireCurrentAsync(deadline.Token).ConfigureAwait(false);
            var pages = snapshot.NativePages.Select((geometry, index) => new EditingPage(Guid.NewGuid(), snapshot.Id,
                index, geometry, new(0), geometry.Bounds)).ToImmutableArray();
            var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(captureId, OutputLocalProvenance.FaxFolder),
                captured.Version, 0, true, new(false, true, false), new(false, true, false));
            Selection = new(OutputTransport.Email, "", [new(facts, true,
                new("Факс", null, true, "fax", true, 0, ""), OutputContentKind.Paged,
                new(0, pages, snapshot.PreferredOutput, false, false, false, false),
                [new(snapshot.Id, pages.Length)], OutputPageChoice.All, [])]);
            Trace(captureId, "CaptureSource", "Captured");
        }
        catch (Exception error) { Trace(captureId, "CaptureSource", "Refused", error); throw; }
        finally { gate.Release(); }
    }

    private bool Matches(MailDraft draft) => !closing && snapshot is not null && draft is not null && draft.ActorId == actor &&
        draft.ResponseContext is null && draft.ReplyItemId is null && draft.Attachments.Transport == OutputTransport.Email &&
        !draft.Attachments.Items.IsDefault && draft.Attachments.Items.Length == 1 && Selection.Items.Length == 1 &&
        draft.Attachments.Items[0] with { IsSelected = Selection.Items[0].IsSelected } == Selection.Items[0];

    private async Task RequireCurrentAsync(CancellationToken token)
    {
        var current = await workspace.ReadAsync(actor, captured.Id, token).ConfigureAwait(false);
        if (current is null || !current.Rights.Read || !current.Rights.MailResend) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (current.Version != captured.Version || current.Id != captured.Id || current.FolderId != captured.FolderId ||
            current.Direction != captured.Direction || current.FileName != captured.FileName || current.Saved != captured.Saved)
            throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
    }

    /// <inheritdoc />
    public async ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token)
    {
        if (!Matches(draft)) return OutputFactsReadResult.Unavailable();
        using var scope = DiagnosticOperationScope.Begin(logger, draft.IntentId);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            await RequireCurrentAsync(deadline.Token).ConfigureAwait(false);
            if (!await provider.IsCacheSourceCurrentAsync(snapshot!, deadline.Token).ConfigureAwait(false))
                return OutputFactsReadResult.Unavailable();
            return OutputFactsReadResult.Completed(draft.Attachments.Items.Where(item => item.IsSelected)
                .Select(item => item.CapturedFacts).ToImmutableArray());
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (OperationCanceledException error) { Trace(draft.IntentId, "CurrentFacts", "TimedOut", error); return OutputFactsReadResult.TimedOut(); }
        catch (Exception error) { Trace(draft.IntentId, "CurrentFacts", "Unavailable", error); return OutputFactsReadResult.Unavailable(); }
    }

    /// <inheritdoc />
    public async ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token)
    {
        if (request is null || !request.Draft.IsValid() || !Matches(request.Draft)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        using var scope = DiagnosticOperationScope.Begin(logger, request.Draft.IntentId);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            var reviewed = FinishedLocalDeliveryArtifacts.RequireReview(request.Draft.Attachments,
                await ReadFactsAsync(request.Draft, deadline.Token).ConfigureAwait(false), false, deadline.Token).Plan!;
            if (JsonSerializer.Serialize(reviewed) != JsonSerializer.Serialize(request.Plan)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            await intents.CaptureFaxAsync(request, new(request.Draft.IntentId, actor, captured.Id, captured.Version), deadline.Token).ConfigureAwait(false);
            var item = reviewed.Items.Single();
            var graph = new DocumentEditingSnapshot(item.ReviewedFacts.EditingRevision, item.Pages, item.Format!.Value,
                false, false, false, false, item.Annotations);
            // Локальный факс имеет IsNotFromDB: без вымышленной архивной отметки LogEmail/#E.
            var output = await provider.PrepareNativeOutputAsync(graph, [snapshot!], deadline.Token).ConfigureAwait(false);
            outputs.Add(output);
            await RequireCurrentAsync(deadline.Token).ConfigureAwait(false);
            var hold = await ((IArchiveMailArtifactAccess)provider).AcquireMailFinishedAsync(
                [(item.ReviewedFacts.ItemId, new(output.Id, output.PreferredOutput, output.NativePages.Length, output.Bytes, output.Sha256))], deadline.Token).ConfigureAwait(false);
            holds.Add(hold); Trace(request.Draft.IntentId, "FinishedHold", "Prepared"); return new Prepared(request, hold);
        }
        catch (Exception error) { Trace(request.Draft.IntentId, "PrepareSource", "Refused", error); throw; }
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

    private void Trace(Guid intent, string step, string outcome, Exception? error = null)
    {
        try
        {
            logger.Log(error is null ? LogLevel.Information : error is DeliveryRefusalException or OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
                new EventId(error is null ? 2438 : 2439, error is null ? "FaxMailSourcePhase" : "FaxMailSourceFailure"), error,
                "Fax mail {RequestId} {FaxId} {Step} ended with {Outcome}", intent, captured.Id, step, outcome);
        }
        catch { /* Диагностика не может освободить или переназначить источник факса. */ }
    }

    /// <summary>Сначала завершается доставка; ошибки освобождения сохраняют точных владельцев и не повторяют отправку и аудит.</summary>
    public async ValueTask DisposeAsync()
    {
        closing = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6)); await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            foreach (var hold in holds.ToArray()) { await hold.ReleaseAsync(deadline.Token).ConfigureAwait(false); holds.Remove(hold); }
            foreach (var output in outputs.ToArray()) { await output.DisposeAsync().ConfigureAwait(false); outputs.Remove(output); }
            if (snapshot is not null) { await snapshot.DisposeAsync().ConfigureAwait(false); snapshot = null; }
            Trace(captureId, "Close", "Released");
        }
        catch (Exception error) { Trace(captureId, "Close", "CleanupRequired", error); throw; }
        finally { gate.Release(); }
    }
}
