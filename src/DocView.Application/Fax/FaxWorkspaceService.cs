using System.Security.Cryptography;
using System.Text.Json;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Разрешённая граница исходного списка факсов и изменений; реальное сопоставление сохраняет прежние SQL-цели и побочные эффекты.</summary>
public interface IFaxWorkspaceStore
{
    /// <summary>Отложенная страница точного направления и несохранённых факсов с текущими правами оператора.</summary>
    ValueTask<FaxPage> ListAsync(FaxPageRequest request, CancellationToken token);
    /// <summary>Читает точный зафиксированный факс и права, а не текущую строку интерфейса и не выдуманный архивный идентификатор.</summary>
    ValueTask<FaxSummary?> ReadAsync(int actorId, int faxId, CancellationToken token);
    /// <summary>Повторно проверяет права и версию непосредственно перед единственным прежним изменением и возвращает фактическое либо неопределённое подтверждение.</summary>
    ValueTask<DeliveryReceipt> MutateAsync(FaxMutation mutation, CancellationToken token);
    /// <summary>Один исходный пакетный UPDATE SetField; неподдерживающие поставщики отказывают без резервной построчной записи.</summary>
    ValueTask<DeliveryReceipt> SetReadBatchAsync(FaxReadBatch batch, CancellationToken token) =>
        ValueTask.FromResult(new DeliveryReceipt(batch.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable));
}
/// <summary>Поиск запоздавшего файла по разрешённым папке и факсу; без запасного произвольного пути.</summary>
public interface IFaxFileLocator
{
    /// <summary>Возвращает принадлежащее операции чтение точного файла либо недоступность при несовпадении порядка поступления SQL и файла.</summary>
    ValueTask<IIncomingFileRead?> OpenAsync(int actorId, FaxSummary fax, CancellationToken token);
}

/// <summary>Отдельный отложенный список факсов, свойства входящих, спам, прочтение и защита закрытого намерения от дубликатов.</summary>
public sealed class FaxWorkspaceService(IFaxWorkspaceStore store, IFaxFileLocator files, DeliveryCoordinator delivery)
{
    /// <summary>Фиксирует один набор отметок прочтения входящей папки, перепроверяет каждую строку и не повторяет запись с неизвестным результатом.</summary>
    public Task<DeliveryReceipt> SetReadBatchAsync(FaxReadBatch batch, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (!batch.IsValid()) return Task.FromResult(new DeliveryReceipt(batch.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        string fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(batch)));
        return delivery.SendAsync(batch.IntentId, fingerprint, PrepareAsync, (_, cancellation) => store.SetReadBatchAsync(batch, cancellation), token);
        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            foreach (var target in batch.Targets)
            {
                var row = await store.ReadAsync(batch.ActorId, target.Id, cancellation).ConfigureAwait(false);
                if (row is null || !ValidRow(row) || !row.Rights.Read || !row.Rights.EditIncoming || row.Direction != FaxDirection.Incoming || row.FolderId != batch.FolderId)
                    throw new DeliveryRefusalException(DeliveryIssue.Denied);
                if (row.Id != target.Id || row.Version != target.Version) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            }
            return new MutationAdmission();
        }
    }
    /// <summary>Загружает одну ограниченную страницу; сохраняет строки запоздавших файлов, не отбрасывая разрешённые факсы незаметно.</summary>
    public async ValueTask<FaxPage> ListAsync(FaxPageRequest request, CancellationToken token)
    {
        if (request is null || !request.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var page = await store.ListAsync(request, deadline.Token).ConfigureAwait(false);
        if (page is null || page.Items.IsDefault || page.Items.Length > 100 ||
            page.Items.Any(x => !ValidRow(x) || x.FolderId != request.FolderId || x.Direction != request.Direction ||
                !x.Rights.Read || request.UnsavedOnly && x.Saved) || page.Items.Select(x => x.Id).Distinct().Count() != page.Items.Length)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return page;
    }

    /// <summary>Перепроверяет зафиксированные идентификатор и версию до поиска запоздавшего файла; возвращённым удержанием чтения владеет вызывающая сторона.</summary>
    public async ValueTask<IIncomingFileRead?> OpenAsync(int actorId, int faxId, Guid version, CancellationToken token)
    {
        if (actorId <= 0 || faxId <= 0 || version == Guid.Empty) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var row = await store.ReadAsync(actorId, faxId, deadline.Token).ConfigureAwait(false);
        if (row is null || !ValidRow(row) || !row.Rights.Read) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (row.Id != faxId || row.Version != version) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        return await files.OpenAsync(actorId, row, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Меняет только зафиксированную допустимую входящую строку; повторы возвращают исходную квитанцию намерения.</summary>
    public Task<DeliveryReceipt> MutateAsync(FaxMutation mutation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(mutation);
        if (mutation.IntentId == Guid.Empty || mutation.ActorId <= 0 || mutation.FaxId <= 0 || mutation.Version == Guid.Empty ||
            !Enum.IsDefined(mutation.Kind) || mutation.Description is not { Length: <= 4000 })
            return Task.FromResult(new DeliveryReceipt(mutation.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(mutation)));
        return delivery.SendAsync(mutation.IntentId, fingerprint, PrepareAsync,
            (_, cancellation) => store.MutateAsync(mutation, cancellation), token);

        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            var row = await store.ReadAsync(mutation.ActorId, mutation.FaxId, cancellation).ConfigureAwait(false);
            if (row is null || !ValidRow(row) || !row.Rights.Read || !row.Rights.EditIncoming || row.Direction != FaxDirection.Incoming)
                throw new DeliveryRefusalException(DeliveryIssue.Denied);
            if (row.Id != mutation.FaxId || row.Version != mutation.Version) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            return new MutationAdmission();
        }
    }
    private static bool ValidRow(FaxSummary row) => row is not null && row.Id > 0 && row.FolderId > 0 &&
        Enum.IsDefined(row.Direction) && row.Version != Guid.Empty && row.Rights is not null &&
        row.Description is { Length: <= 4000 } && row.FileName is { Length: > 0 and <= 255 } &&
        row.FileName.IndexOfAny(['/', '\\', ':', '\0']) < 0 && row.Sender is { Length: <= 1024 } && row.Recipient is { Length: <= 1024 };
    private sealed class MutationAdmission : IPreparedDelivery
    { public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask; }
}
