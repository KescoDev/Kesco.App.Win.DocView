using DocView.Application;
using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Владение реальным источником получения факса поверх фактически удерживаемых файлов и существующего поставщика изображений.</summary>
/// <remarks>One source per exact window acquisition, at most sixteen retained entries. Fresh original SQL fax
/// facts/association precede and follow capture/preparation. No fabricated archive IDs, input path reopening,
/// original deletion, new store or dispatcher work. The native save root owns this registry through queue/durable
/// handoff; a saved/unknown operation never reopens or registers its old source during reconciliation.</remarks>
public sealed class NativeFaxSourceRegistry(ProcessEditingArtifactProvider provider, IDocumentFaxSaveFactsReader facts,
    int actor, ILogger<NativeFaxSourceRegistry> logger) : IDocumentSaveFaxSourceReader, IAsyncDisposable
{
    private sealed class Entry(DocumentFaxSaveCapture capture, string format)
    {
        internal DocumentFaxSaveCapture Capture { get; } = capture;
        internal string Format { get; } = format;
        internal IEditingArtifactLease? Snapshot;
        internal List<IEditingArtifactLease> FailedSources { get; } = [];
        internal FinishedDocumentSaveArtifactBorrow? Borrow;
        internal AcquiredFaxDocumentSaveSource? Source;
        internal Stream? HeldStream;
        internal Func<CancellationToken, ValueTask>? ReleaseHold;
        internal bool StreamReleased, HoldReleased;
    }
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly List<Entry> entries = [];
    private bool closing;
    private void Trace(DocumentFaxSaveCapture capture, string step, string outcome, long elapsed, Exception? error = null)
    {
        try
        {
            if (error is null) logger.LogInformation(new EventId(2400, "NativeFaxSourcePhase"),
                "Native fax source {RequestId} {Step} ended with {Outcome} in {ElapsedMs} ms", capture.CaptureId, step, outcome, elapsed);
            else logger.Log(error is DocumentSaveOperationException or OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
                new EventId(2401, "NativeFaxSourceFailure"), error,
                "Native fax source {RequestId} {Step} ended with {Outcome} in {ElapsedMs} ms", capture.CaptureId, step, outcome, elapsed);
        }
        catch { /* Приёмники диагностики никогда не меняют владение источником и полномочия. */ }
    }

    /// <summary>Заимствует фактическое чтение до завершения задачи; удерживает собственный неизменный снимок и владельцев частичной фиксации.</summary>
    /// <remarks>Caller independently owns and observes original-read disposal after completion, including failures.
    /// No concurrent read/seek is allowed during capture. Failed snapshot owners remain in this bounded registry
    /// for observed shutdown cleanup; no source pathname is reopened or deleted.</remarks>
    public async Task<AcquiredFaxDocumentSaveSource> RegisterAsync(DocumentFaxSaveCapture capture,
        IIncomingFileRead original, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(capture); ArgumentNullException.ThrowIfNull(original);
        Entry? entry = null;
        bool admitted = false;
        using var correlation = DiagnosticOperationScope.Begin(logger, capture.CaptureId);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            Trace(capture, "Capture", "Started", 0);
            capture.Facts.Validate();
            if (capture.CaptureId == Guid.Empty || capture.Facts.ActorId != actor || capture.Facts.Origin is not FaxAcquisitionContext ||
                capture.Facts.AssociatedImageId is not null || capture.Facts.TransferEndedAt is null ||
                string.IsNullOrWhiteSpace(capture.Facts.SourceFileName) ||
                !string.Equals(capture.Facts.SourceFileName, original.File.RelativeName, StringComparison.Ordinal) ||
                original.Content is not FileStream { CanRead: true, CanSeek: true, CanWrite: false } stream || original.File.Length <= 0)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            admitted = await gate.WaitAsync(0, token).ConfigureAwait(false);
            if (!admitted) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            if (closing || entries.Count >= 16) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            string? format = NativeSourceFormat.FromPath(original.File.RelativeName);
            if (format is not ("TIF" or "PDF")) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            entry = new(capture, format); entries.Add(entry);
            await RequireFactsAsync(capture, deadline.Token).ConfigureAwait(false);
            using var import = provider.RegisterHeldImport(stream, format);
            entry.Snapshot = await provider.OpenImportAsync(import.Selection, deadline.Token).ConfigureAwait(false);
            if (entry.Snapshot.Bytes != original.File.Length) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            await RequireFactsAsync(capture, deadline.Token).ConfigureAwait(false);
            var descriptor = new DocumentSaveArtifact(entry.Snapshot.Id, entry.Snapshot.PreferredOutput,
                entry.Snapshot.NativePages.Length, entry.Snapshot.Bytes, entry.Snapshot.Sha256);
            entry.Borrow = await provider.BorrowFinishedSaveArtifactAsync(descriptor, deadline.Token).ConfigureAwait(false);
            entry.Borrow.Transfer((held, _, release) => { entry.HeldStream = held; entry.ReleaseHold = release; return entry; });
            entry.Borrow = null;
            if (entry.HeldStream is not FileStream) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            entry.Source = new(Guid.NewGuid(), capture, descriptor); entry.Source.Validate(); outcome = "Captured"; return entry.Source;
        }
        catch (Exception error)
        {
            outcome = error is DocumentSaveOperationException refusal ? refusal.Issue.ToString() : error is OperationCanceledException ? "Cancelled" : "Failed";
            Trace(capture, "Capture", outcome, watch.ElapsedMilliseconds, error);
            throw;
        }
        finally { Trace(capture, "Capture", outcome, watch.ElapsedMilliseconds); if (admitted) gate.Release(); }
    }

    /// <inheritdoc />
    public async Task<IEditingArtifactLease> OpenAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); source.Validate();
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        IEditingArtifactLease? opened = null;
        Entry? entry = null;
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        try
        {
            Trace(source.Capture, "OpenPreparedSource", "Started", 0);
            entry = entries.SingleOrDefault(value => ReferenceEquals(value.Source, source));
            if (closing || entry?.HeldStream is not FileStream held || entry.Snapshot is null || source.Capture.Facts.ActorId != actor)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            await RequireFactsAsync(source.Capture, deadline.Token).ConfigureAwait(false);
            // Завершённое заимствование удерживает исключительный доступ чтения этого снимка до ReleaseHold. Повторный вход
            // в то же чтение вызвал бы взаимную блокировку. Непрерывно удерживаемый дескриптор Windows только для чтения запрещает запись и удаление;
            // проверяем именно этот действующий дескриптор и описание, не получая то же чтение или путь заново.
            if (!held.CanRead || held.CanWrite || held.Length != source.Artifact.Bytes || entry.Snapshot.Sha256 != source.Artifact.Sha256)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            // Выбор импорта одноразовый. Каждая подготовка получает новую регистрацию того же закрытого для изменений
            // удерживаемого снимка, а не старый выбор или исходный путь факса.
            using var registration = provider.RegisterHeldImport(held, entry.Format);
            opened = await provider.OpenImportAsync(registration.Selection, deadline.Token).ConfigureAwait(false);
            entry.FailedSources.Add(opened); // Сохраняем отклонённый источник даже при ошибке его очистки.
            if (opened.Bytes != source.Artifact.Bytes || opened.Sha256 != source.Artifact.Sha256 ||
                opened.NativePages.Length != source.Artifact.Pages || opened.PreferredOutput != source.Artifact.Format)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            await RequireFactsAsync(source.Capture, deadline.Token).ConfigureAwait(false);
            var result = opened; entry.FailedSources.Remove(opened); opened = null; outcome = "Prepared"; return result;
        }
        catch (Exception error)
        {
            outcome = error is DocumentSaveOperationException refusal ? refusal.Issue.ToString() : error is OperationCanceledException ? "Cancelled" : "Failed";
            Trace(source.Capture, "OpenPreparedSource", outcome, watch.ElapsedMilliseconds, error); throw;
        }
        finally
        {
            try { if (opened is not null) { await opened.DisposeAsync().ConfigureAwait(false); entry!.FailedSources.Remove(opened); } }
            finally { Trace(source.Capture, "OpenPreparedSource", outcome, watch.ElapsedMilliseconds); gate.Release(); }
        }
    }

    private async Task RequireFactsAsync(DocumentFaxSaveCapture capture, CancellationToken token)
    {
        var current = await facts.ReadAsync(capture.Facts.Origin, actor, capture.Facts.Fax, token).ConfigureAwait(false);
        if (current is null || current != capture.Facts) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
    }

    /// <summary>После реальной очереди и устойчивой передачи освобождает зафиксированные снимки и удержания; неуспешные записи сохраняются для повтора.</summary>
    public async ValueTask DisposeAsync()
    {
        closing = true;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            foreach (var entry in entries.ToArray())
            {
                try
                {
                    foreach (var failedSource in entry.FailedSources.ToArray())
                    { await failedSource.DisposeAsync(); entry.FailedSources.Remove(failedSource); }
                    if (entry.Borrow is not null) { await entry.Borrow.DisposeAsync(); entry.Borrow = null; }
                    if (!entry.StreamReleased && entry.HeldStream is not null) { await entry.HeldStream.DisposeAsync(); entry.StreamReleased = true; }
                    if (!entry.HoldReleased && entry.ReleaseHold is not null) { await entry.ReleaseHold(deadline.Token); entry.HoldReleased = true; }
                    if (entry.Snapshot is not null) { await entry.Snapshot.DisposeAsync(); entry.Snapshot = null; }
                    entries.Remove(entry);
                    Trace(entry.Capture, "ReleaseCapture", "Released", 0);
                }
                catch (Exception error)
                { Trace(entry.Capture, "ReleaseCapture", "CleanupRequired", 0, error); }
            }
            if (entries.Count != 0) throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
        finally { gate.Release(); }
    }
}
