using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Latest-selection work membership admission; menu reads are synchronous and never execute SQL.</summary>
public sealed class DocumentMenuWorkAdmission60 : IAsyncDisposable
{
    private readonly WorkBatchService service;
    private readonly object gate = new();
    private readonly Channel<Request> queue = Channel.CreateBounded<Request>(new BoundedChannelOptions(1)
        { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly Task consumer;
    private CancellationTokenSource? active;
    private int? employee;
    private int[] ids = [];
    private long revision;
    private bool closed;
    private WorkBatchSnapshot? snapshot;

    /// <summary>Caller owns this controller and drains it before disposing the borrowed service.</summary>
    public DocumentMenuWorkAdmission60(WorkBatchService service)
    { this.service = service; consumer = ConsumeAsync(); }

    /// <summary>Raised on the captured presentation context after admission state changes.</summary>
    public event EventHandler? Changed;

    /// <summary>Admits only a changed set of immutable identities; focus and page navigation reuse the snapshot.</summary>
    public void Select(int? employeeId, IReadOnlyList<int> documentIds)
        => SelectCore(employeeId, documentIds, false);

    private void SelectCore(int? employeeId, IReadOnlyList<int> documentIds, bool force)
    {
        int[] captured = documentIds.Distinct().Order().ToArray();
        if (employeeId is <= 0 || captured.Any(id => id <= 0) || captured.Length > WorkBatchService.MaximumDocuments)
            throw new ArgumentException("Invalid work menu selection.");
        lock (gate)
        {
            if (closed || !force && employee == employeeId && ids.SequenceEqual(captured)) return;
            employee = employeeId; ids = captured; snapshot = null; revision++; active?.Cancel();
            queue.Writer.TryWrite(new(revision, employeeId, captured));
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Unknown, pending and failed reads remain null, never an invented absence of membership.</summary>
    public bool? Membership(int documentId)
    {
        lock (gate)
            return snapshot?.Documents.FirstOrDefault(value => value.DocumentId == documentId) is { } document
                ? document.Placements.Count > 0 : null;
    }

    /// <summary>After a work mutation, explicitly re-admits the current selection.</summary>
    public void Invalidate()
    {
        int? capturedEmployee; int[] capturedIds;
        lock (gate) { capturedEmployee = employee; capturedIds = ids; }
        SelectCore(capturedEmployee, capturedIds, true);
    }

    private async Task ConsumeAsync()
    {
        await foreach (var request in queue.Reader.ReadAllAsync())
        {
            CancellationTokenSource cancellation;
            lock (gate)
            {
                if (closed || request.Revision != revision || request.Employee is null || request.Ids.Length == 0) continue;
                active = cancellation = new();
            }
            bool publish = false;
            try
            {
                var result = await service.ReadAsync(request.Employee.Value, request.Ids, cancellation.Token);
                lock (gate)
                    if (!closed && request.Revision == revision && !cancellation.IsCancellationRequested)
                    { snapshot = result; publish = true; }
            }
            // Service already logs failures; unavailable membership does not authorize a mutation.
            catch (Exception) { }
            finally
            {
                lock (gate) { if (ReferenceEquals(active, cancellation)) active = null; cancellation.Dispose(); }
            }
            if (publish) Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Cancels the owned read and waits for its provider operation to finish.</summary>
    public async ValueTask DisposeAsync()
    {
        lock (gate) { closed = true; snapshot = null; active?.Cancel(); queue.Writer.TryComplete(); }
        await consumer;
    }

    private sealed record Request(long Revision, int? Employee, int[] Ids);
}
