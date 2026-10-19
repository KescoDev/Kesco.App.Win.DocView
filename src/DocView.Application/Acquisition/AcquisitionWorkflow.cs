using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Удерживает готовую точную версию файла для чтения; удаление оригинала не входит в обязанности интерфейса.</summary>
public interface IIncomingFileRead : IAsyncDisposable
{
    /// <summary>Зафиксированные метаданные готового файла, неизменные до освобождения чтения.</summary>
    IncomingFile File { get; }
    /// <summary>Принадлежащий объекту поток только для чтения. Получатель сохранения должен зарегистрировать или заимствовать его, не открывая заново путь из интерфейса.</summary>
    Stream Content { get; }
}
/// <summary>Источник с ограниченной областью доступа, отложенным чтением, проверками версии и ограниченными уведомлениями; дескрипторы и наблюдатели принадлежат платформенному адаптеру.</summary>
public interface IIncomingFileSource : IAsyncDisposable
{
    /// <summary>Читает имя и версию одного файла в области поиска факса без перебора всей папки; неподдерживаемый источник отклоняет запрос.</summary>
    ValueTask<IncomingFile?> FindAsync(string relativeName, CancellationToken token) =>
        ValueTask.FromException<IncomingFile?>(new DeliveryRefusalException(DeliveryIssue.Unavailable));
    /// <summary>Читает не более 100 записей; недоступность и превышение ёмкости возвращаются как явно различимые ошибки.</summary>
    ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token);
    /// <summary>Удерживает готовую точную версию для чтения либо возвращает отказ из-за занятости, изменения или недоступности.</summary>
    ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token);
    /// <summary>Только уведомления об устаревании; переполнение требует ограниченного повторного сканирования и не допускает незаметной потери изменений.</summary>
    IAsyncEnumerable<IncomingFileChange> ChangesAsync(CancellationToken token);
}
/// <summary>Разделяет создание нового документа и добавление в зафиксированный текущий документ.</summary>
public enum AcquisitionMode
{
    /// <summary>Создаёт новый архивный документ после фактической проверки допуска к сохранению.</summary>
    NewDocument,
    /// <summary>Добавляет данные в зафиксированный текущий документ без подписи.</summary>
    AddToCurrent
}
/// <summary>Неизменные полномочия целевого объекта, полученные от владельца сохранения или редактора, а не из текущего выбора интерфейса.</summary>
public sealed record AcquisitionTarget(int DocumentId, int? ImageId, Guid ContextId, bool Signed)
{
    /// <summary>У существующего документа может не быть изображения; ноль никогда не является идентификатором.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValidUnsignedTarget => DocumentId > 0 && ImageId is not <= 0 && ContextId != Guid.Empty && !Signed;
}
/// <summary>Один упорядоченный набор файлов; асинхронное обнаружение не должно менять адресата добавления в текущий документ.</summary>
public sealed record AcquisitionRequest(Guid IntentId, int ActorId, AcquisitionMode Mode,
    AcquisitionTarget? Target, ImmutableArray<IncomingFile> Files);
/// <summary>Использует существующий механизм сохранения, сохраняя его регистрацию, полномочия и результат; отдельного хранилища не создаёт.</summary>
public interface IAcquisitionSaveConsumer
{
    /// <summary>Постоянная область механизма и исполнителя операции для подтверждения окончательного результата; null сохраняет осторожную трактовку обычных запросов.</summary>
    string? RecoveryAuthority => null;
    /// <summary>Повторно проверяет полномочия исполнителя и адресата, регистрирует точные потоки и сохраняет все выбранные входные данные.</summary>
    /// <remarks>Unknown/cancel/failure cannot authorize original deletion. Reads all borrows before returning.
    /// Native implementation supplies real EditingImportSelection/DocumentSaveRequest; no synthetic archive IDs.</remarks>
    ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token);
    /// <summary>Запрашивает результат исходной операции у существующего владельца сохранения, без повторной регистрации источников и повторного сохранения.</summary>
    /// <remarks>The default preserves Unknown until composition supplies an authoritative correlated recovery seam.
    /// No second save store is permitted; absence of a result cannot prove that the original import had no effect.</remarks>
    ValueTask<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token) =>
        ValueTask.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed));
    /// <summary>Необязательное подтверждение исходного исполнителя; обычные реализации сохраняют осторожную трактовку результата запроса.</summary>
    /// <remarks>Only an exact correlated terminal abort permits evidence. Cleanup debt remains observable and
    /// must be retried through the original owner; this call must never register inputs or submit a save.</remarks>
    async ValueTask<DeliveryReconciliation> ReconcileWithEvidenceAsync(AcquisitionRequest request, CancellationToken token) =>
        new(await ReconcileAsync(request, token).ConfigureAwait(false));
}

/// <summary>Управляет получением всех источников в пределах срока, защищая намерение от дубликатов и сохраняя зафиксированного адресата.</summary>
public sealed class AcquisitionWorkflow(IIncomingFileSource source, IAcquisitionSaveConsumer save, DeliveryCoordinator delivery)
{
    /// <summary>Запрашивает только исходное намерение сохранения; не получает потоки повторно и не вызывает ImportAsync.</summary>
    public Task<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        string fingerprint;
        try { fingerprint = DocumentSaveAcquisitionCorrelation.Fingerprint(request); }
        catch (ArgumentException) { return Task.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed)); }
        return delivery.ReconcileVerifiedAsync(request.IntentId, fingerprint,
            cancellation => save.ReconcileWithEvidenceAsync(request, cancellation), token, save.RecoveryAuthority);
    }
    /// <summary>Получает все готовые источники до сохранения; при ошибке освобождает уже удержанные источники и не отправляет неполный набор.</summary>
    public Task<DeliveryReceipt> ImportAsync(AcquisitionRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.IntentId == Guid.Empty || request.ActorId <= 0 || !Enum.IsDefined(request.Mode) || request.Files.IsDefaultOrEmpty ||
            request.Files.Length > 100 || request.Files.Any(x => x is null || x.SourceId == Guid.Empty || x.Length <= 0) ||
            request.Files.Select(x => (x.SourceId, x.RelativeName)).Distinct().Count() != request.Files.Length ||
            request.Mode == AcquisitionMode.AddToCurrent && request.Target is not { IsValidUnsignedTarget: true } ||
            request.Mode == AcquisitionMode.NewDocument && request.Target is not null)
            return Task.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(request)));
        return delivery.SendAsync(request.IntentId, fingerprint, PrepareAsync, SubmitAsync, token);

        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            var held = new AcquisitionReads(request);
            try
            {
                foreach (var file in request.Files)
                {
                    for (int probe = 0; ; probe++)
                    {
                        try { held.Add(await source.OpenReadyAsync(file, cancellation).ConfigureAwait(false)); break; }
                        catch (DeliveryRefusalException refusal) when (refusal.Issue == DeliveryIssue.Busy && probe < 11)
                        { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, 100 * (probe + 1))), cancellation).ConfigureAwait(false); }
                    }
                }
                return held;
            }
            catch (Exception failure)
            {
                held.PreparationIssue = failure is DeliveryRefusalException refusal ? refusal.Issue :
                    failure is OperationCanceledException ? DeliveryIssue.Cancelled : DeliveryIssue.PreparationFailed;
                return held;
            }
        }
        ValueTask<DeliveryReceipt> SubmitAsync(IPreparedDelivery owner, CancellationToken cancellation) =>
            save.ImportAsync(request, ((AcquisitionReads)owner).Sources, cancellation);
    }

    private sealed class AcquisitionReads(AcquisitionRequest request) : IPreparedDelivery
    {
        private readonly List<IIncomingFileRead> held = [];
        public DeliveryIssue PreparationIssue { get; set; }
        public ImmutableArray<IIncomingFileRead> Sources => held.ToImmutableArray();
        public void Add(IIncomingFileRead file)
        {
            held.Add(file);
            if (file.File != request.Files[held.Count - 1] || !file.Content.CanRead || file.Content.CanWrite)
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        }
        public async ValueTask ReleaseAsync(CancellationToken token)
        {
            bool failed = false;
            for (int index = held.Count - 1; index >= 0; index--)
            {
                try { token.ThrowIfCancellationRequested(); await held[index].DisposeAsync().ConfigureAwait(false); held.RemoveAt(index); }
                catch { failed = true; }
            }
            if (failed) throw new IOException("Incoming source release is incomplete.");
        }
    }
}

/// <summary>Фиксирует страницы, поступившие от сканера; потоки устройства или имитатора остаются во владении до завершения импорта.</summary>
public sealed record ScannerPage(int Number, Stream Content);
/// <summary>Контракт устройства не подтверждён исходной реализацией. Реальным реализациям требуется спецификация замены.</summary>
public interface IScannerSource
{
    /// <summary>Выдаёт не более запрошенного конечного числа страниц; отключение, ошибка или отмена не считаются полным импортом.</summary>
    IAsyncEnumerable<ScannerPage> ScanAsync(int maximumPages, CancellationToken token);
}
