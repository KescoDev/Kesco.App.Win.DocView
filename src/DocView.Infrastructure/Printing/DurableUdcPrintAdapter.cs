using System.Collections.Immutable;
using System.Globalization;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Оболочка исполнителя UDC, фиксирующая фактически отправленное намерение, а не начальный черновик настроек.</summary>
/// <remarks>Each original intent owns its native adapter and DPAPI metadata. Restart reconciliation reads only
/// the existing job; it never invokes Submit. Composition borrows the catalog and drains this wrapper before it.</remarks>
public sealed class DurableUdcPrintAdapter(FileUdcJobStore store, IPrinterCatalog catalog,
    Func<UdcPrintCapture, IPrintAdapter> createAdapter, int actorId, string printer,
    int documentId, int imageId, string callbackExecutable, ILogger<DurableUdcPrintAdapter>? diagnosticLogger = null,
    int electronicFormId = 0, Guid? formRenditionRegistration = null)
    : IPrintAdapter, IPrinterCatalog, IAsyncDisposable
{
    private readonly ILogger logger = diagnosticLogger ?? NullLogger<DurableUdcPrintAdapter>.Instance;
    private readonly Dictionary<Guid, IPrintAdapter> adapters = [];
    private readonly Dictionary<string, Guid> jobs = [];
    private readonly SemaphoreSlim gate = new(1, 1);
    private bool closed;

    /// <inheritdoc />
    public ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token) => catalog.ListAsync(token);
    /// <inheritdoc />
    public ValueTask<PrintSurface> ReadSurfaceAsync(string selectedPrinter, PrintOrientation orientation, CancellationToken token) =>
        catalog.ReadSurfaceAsync(selectedPrinter, orientation, token);

    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token)
    {
        var request = preparation.Request;
        using var scope = DiagnosticOperationScope.Begin(logger, request.IntentId);
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Busy);
        bool dispatch = false;
        try
        {
            if (closed || adapters.Count >= 128 || request.ActorId != actorId || request.Printer != printer)
                throw new DeliveryRefusalException(DeliveryIssue.Denied);
            var target = new UdcPrintCapture(request.IntentId, documentId, imageId, electronicFormId > 0 ? electronicFormId : request.Form?.FormId ?? 0,
                DateTime.UtcNow, callbackExecutable, formRenditionRegistration);
            var capture = await store.PrepareAsync(request, target, token).ConfigureAwait(false);
            var adapter = createAdapter(target); adapters.Add(request.IntentId, adapter);
            await store.MarkDispatchedAsync(capture, token).ConfigureAwait(false); dispatch = true;
            Trace("Dispatch", "Started");
            var receipt = await adapter.SubmitAsync(preparation, token).ConfigureAwait(false);
            if (!receipt.IsValidFor(request.IntentId)) throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
            await BindJobAsync(receipt, token).ConfigureAwait(false);
            Trace("Dispatch", receipt.State.ToString()); return receipt;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Trace("Dispatch", dispatch ? "Unknown" : "Refused", error);
            return new(request.IntentId, dispatch ? DeliveryState.Unknown : DeliveryState.NotStarted,
                dispatch ? DeliveryIssue.Unconfirmed : error is DeliveryRefusalException refusal ? refusal.Issue :
                error is OperationCanceledException ? DeliveryIssue.Cancelled : DeliveryIssue.Unavailable);
        }
        finally { gate.Release(); }
    }

    /// <summary>Загружает только исходные защищённые данные и запрашивает название задания с одноразовым идентификатором; без новой отправки и аудита.</summary>
    public async ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actor, CancellationToken token)
    {
        using var scope = DiagnosticOperationScope.Begin(logger, intentId);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (closed || actor != actorId) return new(intentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
            var capture = await store.ReadAsync(intentId, token).ConfigureAwait(false);
            if (capture is null || !capture.DispatchStarted || capture.ActorId != actorId || capture.Printer != printer ||
                capture.Target.DocumentId != documentId || capture.Target.ImageId != imageId ||
                capture.Target.CallbackExecutable != callbackExecutable) return new(intentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
            if (!adapters.TryGetValue(intentId, out var adapter))
            {
                if (adapters.Count >= 128) return new(intentId, DeliveryState.Unknown, DeliveryIssue.Capacity);
                adapters.Add(intentId, adapter = createAdapter(capture.Target));
            }
            var receipt = await adapter.ReconcileAsync(intentId, actor, token).ConfigureAwait(false);
            if (!receipt.IsValidFor(intentId)) throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
            await BindJobAsync(receipt, token).ConfigureAwait(false); Trace("Reconcile", receipt.State.ToString()); return receipt;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { Trace("Reconcile", "Unknown", error); return new(intentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed); }
        finally { gate.Release(); }
    }

    private async Task BindJobAsync(DeliveryReceipt receipt, CancellationToken token)
    {
        if (receipt.State != DeliveryState.Accepted) return;
        if (!int.TryParse(receipt.RemoteId, NumberStyles.None, CultureInfo.InvariantCulture, out int job) || job <= 0)
            throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
        await store.ObserveJobAsync(receipt.IntentId, actorId, job, token).ConfigureAwait(false);
        jobs[receipt.RemoteId!] = receipt.IntentId; Trace("ObserveJob", "Persisted");
    }

    /// <inheritdoc />
    public async ValueTask<bool> CancelAsync(string jobId, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try { return !closed && jobs.TryGetValue(jobId, out var intent) && await adapters[intent].CancelAsync(jobId, token).ConfigureAwait(false); }
        finally { gate.Release(); }
    }
    /// <inheritdoc />
    public async ValueTask<bool> RetryCleanupAsync(CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            bool released = true;
            foreach (var adapter in adapters.Values) released &= await adapter.RetryCleanupAsync(token).ConfigureAwait(false);
            return released;
        }
        finally { gate.Release(); }
    }
    /// <summary>Дожидается всех исходных адаптеров; частичное закрытие сохраняет неосвобождённых владельцев для явного повтора.</summary>
    public async ValueTask DisposeAsync()
    {
        if (!await gate.WaitAsync(TimeSpan.FromMinutes(3)).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
        try
        {
            closed = true; bool failed = false;
            foreach (var entry in adapters.ToArray())
            {
                using var correlation = DiagnosticOperationScope.Begin(logger, entry.Key);
                try { if (entry.Value is IAsyncDisposable owner) await owner.DisposeAsync().ConfigureAwait(false); adapters.Remove(entry.Key); }
                catch (Exception error) { failed = true; Trace("ReleaseCapture", "CleanupRequired", error); }
            }
            if (failed) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
        }
        finally { gate.Release(); }
    }
    private void Trace(string step, string outcome, Exception? error = null)
    {
        try
        {
            logger.Log(error is null ? LogLevel.Information : error is DeliveryRefusalException or OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
                new EventId(error is null ? 2430 : 2431, error is null ? "UdcJobPhase" : "UdcJobFailure"), error,
                "UDC original job {Step} ended with {Outcome}", step, outcome);
        }
        catch { /* Диагностический вывод не может изменить полномочия задания. */ }
    }
}
