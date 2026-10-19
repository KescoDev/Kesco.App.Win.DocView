using DocView.Application;
using DocView.Domain;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Один точный удерживаемый ответ UDC через проверку TIFF средствами формата, проверку только фиксации и исходную отправку сохранения.</summary>
/// <remarks>Caller independently establishes printer profile/job/callback authority and owns the original stream.
/// This producer borrows ports, owns an existing provider snapshot/finished hold/registration, and never moves or
/// deletes the original. Close follows UdcReturnWorkflow drain; retained cleanup is retryable. No second save store
/// or filename-based permission. Native callback/profile and fresh-process identity remain separate configured gates.</remarks>
public sealed class HeldUdcSaveRequestFactory : IUdcSaveRequestFactory, IAsyncDisposable
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly UdcReturnRequest captured;
    private readonly FileStream original;
    private readonly DocumentSaveBackend backend;
    private readonly ILogger<HeldUdcSaveRequestFactory> logger;
    private readonly Func<UdcReturnRequest, LocalDocumentSaveSource, CancellationToken, Task<DocumentSaveRequest?>> review;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private IEditingArtifactLease? inspected;
    private HeldSnapshot? held;
    private EditingImportChoice? registration;
    private bool closing, attempted;

    /// <summary>Связывает внешне установленный точный ответ и заимствованный дескриптор объекта только для чтения без ввода-вывода.</summary>
    public HeldUdcSaveRequestFactory(ProcessEditingArtifactProvider provider, UdcReturnRequest captured, FileStream heldSource,
        DocumentSaveBackend backend, Func<UdcReturnRequest, LocalDocumentSaveSource, CancellationToken, Task<DocumentSaveRequest?>> review,
        ILogger<HeldUdcSaveRequestFactory>? logger = null)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider)); this.captured = captured ?? throw new ArgumentNullException(nameof(captured));
        original = heldSource ?? throw new ArgumentNullException(nameof(heldSource)); this.review = review ?? throw new ArgumentNullException(nameof(review));
        var identity = UdcFileIdentity.Parse(captured.FileName);
        if (!Enum.IsDefined(backend) || !original.CanRead || !original.CanSeek || original.CanWrite || captured.IntentId == Guid.Empty ||
            captured.FileVersion == Guid.Empty || captured.ActorId <= 0 || captured.Pages is < 1 or > DocumentEditingState.MaximumPages ||
            identity is null || identity.DocumentId != captured.DocumentId || identity.TypeId != captured.TypeId)
            throw new ArgumentException("Exact held UDC callback required.");
        this.backend = backend;
        this.logger = logger ?? NullLogger<HeldUdcSaveRequestFactory>.Instance;
    }

    /// <summary>Исходный проверенный запрос для восстановления существующего владельца; не реальный перезапуск и не токен прав.</summary>
    public DocumentSaveRequest? CapturedRequest { get; private set; }

    /// <inheritdoc />
    public async ValueTask<DocumentSaveRequest> CreateAsync(UdcReturnRequest callback, CancellationToken token)
    {
        using var correlation = DiagnosticOperationScope.Begin(logger, captured.IntentId);
        var watch = Stopwatch.StartNew();
        Trace("Create", "Started", 0);
        try
        {
            var request = await CreateCoreAsync(callback, token).ConfigureAwait(false);
            Trace("Create", "Prepared", watch.ElapsedMilliseconds); return request;
        }
        catch (Exception error)
        { Trace("Create", "Refused", watch.ElapsedMilliseconds, error); throw; }
    }

    private async ValueTask<DocumentSaveRequest> CreateCoreAsync(UdcReturnRequest callback, CancellationToken token)
    {
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            if (closing) throw new DocumentSaveOperationException(DocumentSaveIssue.Cancelled);
            if (callback != captured) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (CapturedRequest is not null) return CapturedRequest;
            if (attempted) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            attempted = true;
            Trace("Inspect", "Started", 0);
            using var inspectChoice = provider.RegisterHeldImport(original, "TIF");
            inspected = await provider.OpenImportAsync(inspectChoice.Selection, deadline.Token).ConfigureAwait(false);
            if (inspected.PreferredOutput != EditingOutputFormat.Tiff || inspected.NativePages.Length != captured.Pages)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            var descriptor = new DocumentSaveArtifact(inspected.Id, EditingOutputFormat.Tiff, inspected.NativePages.Length, inspected.Bytes, inspected.Sha256);
            await using var borrow = await provider.BorrowFinishedSaveArtifactAsync(descriptor, deadline.Token).ConfigureAwait(false);
            held = borrow.Transfer((stream, _, release) => new HeldSnapshot(stream, release,
                (step, error) => Trace(step, "CleanupRequired", 0, error)));
            registration = provider.RegisterHeldImport(held.Stream, "TIF");
            var source = new LocalDocumentSaveSource(registration.Selection);
            Trace("Review", "Started", 0);
            var request = await review(captured, source, deadline.Token).ConfigureAwait(false)
                ?? throw new DocumentSaveOperationException(DocumentSaveIssue.Cancelled);
            request.Validate();
            if (request.OperationId != captured.IntentId || request.ActorId != captured.ActorId || request.Source != source ||
                request.Intent.DocumentId != captured.DocumentId || request.Selection.Format != EditingOutputFormat.Tiff || request.Fax is not null ||
                request.Selection.Fragment is not null || !request.Selection.EditingPages.IsEmpty || request.Selection.RetainPageRemainder ||
                !request.Selection.ClientPageIndices.IsEmpty && !request.Selection.ClientPageIndices.SequenceEqual(Enumerable.Range(0, captured.Pages)) ||
                (request.DestinationOrigin is SimulatorDocumentContext) != (backend == DocumentSaveBackend.SimulatorArchive) ||
                (captured.TypeId == 0 ? request.Intent.Mode != DocumentSaveMode.NewImage || request.Intent.PrintedFormId is not null :
                    request.Intent.Mode != DocumentSaveMode.PrintedForm || request.Intent.PrintedFormId != captured.TypeId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            CapturedRequest = request; return request;
        }
        finally { gate.Release(); }
    }

    /// <summary>Останавливает работу фабрики, дожидается её и освобождает только собственные регистрации, удержания и снимки; повторное закрытие повторяет незавершённые шаги.</summary>
    public async ValueTask DisposeAsync()
    {
        using var correlation = DiagnosticOperationScope.Begin(logger, captured.IntentId);
        var watch = Stopwatch.StartNew();
        Trace("ReleaseCapture", "Started", 0);
        try { await ReleaseAsync().ConfigureAwait(false); Trace("ReleaseCapture", "Released", watch.ElapsedMilliseconds); }
        catch (Exception error) { Trace("ReleaseCapture", "CleanupRequired", watch.ElapsedMilliseconds, error); throw; }
    }

    private async ValueTask ReleaseAsync()
    {
        closing = true; lifetime.Cancel();
        if (!await gate.WaitAsync(TimeSpan.FromMinutes(3)).ConfigureAwait(false)) throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        try
        {
            registration?.Dispose(); registration = null;
            if (held is not null) { await held.ReleaseAsync().ConfigureAwait(false); held = null; }
            if (inspected is not null) { await inspected.DisposeAsync().ConfigureAwait(false); inspected = null; }
        }
        finally { gate.Release(); }
    }

    /// <summary>Замкнутые коды фаз и фактические исключения проходят общий механизм скрытия чувствительных данных; имена и пути ответа не передаются.</summary>
    private void Trace(string step, string outcome, long elapsed, Exception? error = null)
    {
        try
        {
            var level = error is null ? LogLevel.Information : error is DocumentSaveOperationException or OperationCanceledException ? LogLevel.Warning : LogLevel.Error;
            logger.Log(level, new EventId(error is null ? 2420 : 2421, error is null ? "UdcSaveSourcePhase" : "UdcSaveSourceFailure"), error,
                "UDC save source {Step} ended with {Outcome} and {IssueCode} in {ElapsedMs} ms",
                step, outcome, error is DocumentSaveOperationException refusal ? refusal.Issue.ToString() : error is OperationCanceledException ? "Cancelled" : error is null ? "None" : "DependencyFailed", elapsed);
        }
        catch { /* Журналирование не может изменить полномочия обратного вызова или владение. */ }
    }

    private sealed class HeldSnapshot(FileStream stream, Func<CancellationToken, ValueTask> release, Action<string, Exception> failure)
    {
        internal FileStream Stream { get; } = stream;
        private bool streamClosed, holdReleased;
        internal async ValueTask ReleaseAsync()
        {
            bool failed = false;
            if (!streamClosed) { try { await Stream.DisposeAsync().ConfigureAwait(false); streamClosed = true; } catch (Exception error) { failed = true; failure("CloseHeldStream", error); } }
            if (!holdReleased) { try { using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await release(limit.Token).ConfigureAwait(false); holdReleased = true; } catch (Exception error) { failed = true; failure("ReleaseHeldArtifact", error); } }
            if (failed) throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
    }
}
