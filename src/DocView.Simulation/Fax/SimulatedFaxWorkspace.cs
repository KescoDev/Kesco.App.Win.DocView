using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Независимые строки факсов в памяти без записи прежних факсов, журналов, связей и отправителя master.</summary>
public sealed class SimulatedFaxWorkspace : IFaxWorkspaceStore, IFaxFileLocator, IFaxSendPreparation, IFaxSender
{
    private readonly object sync = new();
    private readonly Dictionary<int, FaxSummary> rows;
    private readonly int actorId;
    private readonly SimulatedDeliveryEndpoint endpoint;
    /// <summary>Фактический счётчик изменений имитатора; UDP12 и обновление списка его не увеличивают.</summary>
    public int Mutations { get; private set; }
    /// <summary>Возможность позднего появления файла, независимая от уже видимой строки, аналогичной SQL.</summary>
    public bool FileAvailable { get; set; }
    /// <summary>Неосвобождённые удержания имитируемых источников факса; ноль только после завершения ожидаемого серверного действия.</summary>
    public int Held { get; private set; }
    /// <summary>Создаёт ограниченный тестовый набор конкретного оператора из явно искусственных строк.</summary>
    public SimulatedFaxWorkspace(int actorId, ImmutableArray<FaxSummary> rows, SimulatedDeliveryEndpoint endpoint)
    {
        if (actorId <= 0 || rows.IsDefault || rows.Length > 1000 || rows.Any(x => x is null)) throw new ArgumentException("Synthetic fax context is required.");
        this.actorId = actorId; this.rows = rows.ToDictionary(x => x.Id); this.endpoint = endpoint;
    }
    /// <inheritdoc />
    public ValueTask<FaxPage> ListAsync(FaxPageRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); AuthorizeActor(request.ActorId);
        lock (sync)
        {
            var page = rows.Values.Where(x => x.FolderId == request.FolderId && x.Direction == request.Direction && x.Rights.Read && (!request.UnsavedOnly || !x.Saved))
                .OrderByDescending(x => x.TransferEnded).ThenByDescending(x => x.Id).Skip(request.Offset).Take(101).ToArray();
            return ValueTask.FromResult(new FaxPage(page.Take(100).ToImmutableArray(), page.Length > 100));
        }
    }
    /// <inheritdoc />
    public ValueTask<FaxSummary?> ReadAsync(int actorId, int faxId, CancellationToken token)
    { token.ThrowIfCancellationRequested(); AuthorizeActor(actorId); lock (sync) return ValueTask.FromResult(rows.GetValueOrDefault(faxId)); }
    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> MutateAsync(FaxMutation mutation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); AuthorizeActor(mutation.ActorId);
        lock (sync)
        {
            var row = rows.GetValueOrDefault(mutation.FaxId);
            if (row is null || !row.Rights.Read || !row.Rights.EditIncoming || row.Direction != FaxDirection.Incoming)
                return ValueTask.FromResult(new DeliveryReceipt(mutation.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied));
            if (row.Version != mutation.Version) return ValueTask.FromResult(new DeliveryReceipt(mutation.IntentId, DeliveryState.NotStarted, DeliveryIssue.SourceChanged));
            rows[row.Id] = mutation.Kind switch
            {
                FaxMutationKind.Description => row with { Description = mutation.Description, Version = Guid.NewGuid() },
                FaxMutationKind.Spam => row with { Spam = mutation.Value, Version = Guid.NewGuid() },
                FaxMutationKind.Read => row with { Read = mutation.Value, Version = Guid.NewGuid() },
                _ => throw new DeliveryRefusalException(DeliveryIssue.Invalid)
            };
            Mutations++; return ValueTask.FromResult(new DeliveryReceipt(mutation.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "SIM-MUTATION-" + mutation.IntentId.ToString("N")));
        }
    }
    /// <inheritdoc />
    public ValueTask<IIncomingFileRead?> OpenAsync(int actorId, FaxSummary fax, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); AuthorizeActor(actorId);
        lock (sync)
        {
            if (!rows.TryGetValue(fax.Id, out var current) || current != fax || !current.Rights.Read) throw new DeliveryRefusalException(DeliveryIssue.Denied);
            if (!FileAvailable) return ValueTask.FromResult<IIncomingFileRead?>(null);
            return ValueTask.FromResult<IIncomingFileRead?>(new FileRead(new(Guid.NewGuid(), fax.FileName, 1, DateTime.UnixEpoch, DateTime.UnixEpoch,
                DateTime.UnixEpoch, "Synthetic fax", fax.Version.ToString("N"))));
        }
    }
    /// <inheritdoc />
    public ValueTask<IPreparedFax> PrepareAsync(FaxSendRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); AuthorizeActor(request.ActorId);
        lock (sync)
        {
            if (!Allowed(request)) throw new DeliveryRefusalException(DeliveryIssue.Denied);
            Held++; return ValueTask.FromResult<IPreparedFax>(new Prepared(request, () => { lock (sync) Held--; }));
        }
    }
    /// <inheritdoc />
    public ValueTask<bool> AuthorizeAsync(FaxSendRequest request, CancellationToken token)
    { token.ThrowIfCancellationRequested(); AuthorizeActor(request.ActorId); lock (sync) return ValueTask.FromResult(Allowed(request)); }
    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> SubmitAsync(IPreparedFax preparation, CancellationToken token) => endpoint.SubmitAsync(preparation.Request.IntentId, token);
    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, int actorId, CancellationToken token)
    { AuthorizeActor(actorId); return endpoint.ReconcileAsync(id, token); }
    /// <inheritdoc />
    public ValueTask<bool> CancelAsync(string remoteId, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(false); }
    /// <summary>Заменяет уже зарегистрированную строку имитатора для проверки отзыва доступа и позднего связывания.</summary>
    public void Replace(FaxSummary row) { lock (sync) { if (!rows.ContainsKey(row.Id)) throw new ArgumentException("Known fixture required."); rows[row.Id] = row; } }
    private bool Allowed(FaxSendRequest request) => rows.TryGetValue(request.FaxId, out var row) && row.Version == request.Version && row.Rights.Read && row.Rights.Send && FileAvailable;
    private void AuthorizeActor(int value) { if (value != actorId) throw new DeliveryRefusalException(DeliveryIssue.Denied); }
    private sealed class Prepared(FaxSendRequest request, Action released) : IPreparedFax
    {
        private bool closed;
        public FaxSendRequest Request => request;
        public ValueTask ReleaseAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); if (!closed) { closed = true; released(); } return ValueTask.CompletedTask; }
    }
    private sealed class FileRead(IncomingFile file) : IIncomingFileRead
    {
        private readonly MemoryStream stream = new(new byte[] { 1 }, writable: false);
        public IncomingFile File => file;
        public Stream Content => stream;
        public ValueTask DisposeAsync() => stream.DisposeAsync();
    }
}
