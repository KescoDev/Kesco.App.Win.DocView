using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Допуск принадлежности к заданиям для последнего выбора; чтения меню синхронны и никогда не выполняют SQL.</summary>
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

    /// <summary>Вызывающий код владеет контроллером и дожидается его завершения до освобождения заимствованной службы.</summary>
    public DocumentMenuWorkAdmission60(WorkBatchService service)
    { this.service = service; consumer = ConsumeAsync(); }

    /// <summary>Вызывается в зафиксированном контексте представления после изменения состояния допуска.</summary>
    public event EventHandler? Changed;

    /// <summary>Допускает только изменившийся набор неизменяемых идентификаторов; фокус и переходы страниц используют снимок повторно.</summary>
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

    /// <summary>Неизвестные, ожидающие и неудачные чтения остаются null, а не вымышленным отсутствием принадлежности.</summary>
    public bool? Membership(int documentId)
    {
        lock (gate)
            return snapshot?.Documents.FirstOrDefault(value => value.DocumentId == documentId) is { } document
                ? document.Placements.Count > 0 : null;
    }

    /// <summary>После изменения задания явно повторно допускает текущий выбор.</summary>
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

    /// <summary>Отменяет принадлежащее модели чтение и ждёт завершения операции поставщика.</summary>
    public async ValueTask DisposeAsync()
    {
        lock (gate) { closed = true; snapshot = null; active?.Cancel(); queue.Writer.TryComplete(); }
        await consumer;
    }

    private sealed record Request(long Revision, int? Employee, int[] Ids);
}
