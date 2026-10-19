using DocView.Domain;

namespace DocView.Application;

/// <summary>Текущая серверная область архива, прочитанная от точного пользователя Windows без полномочий записи файлов и SQL.</summary>
/// <remarks>Only the SQL repository produces these private values. Infrastructure selects the configured local/network
/// root and verifies it in an owned worker; UI captions or arbitrary paths cannot create archive eligibility.</remarks>
public sealed record NativeDocumentSaveArchive(int ArchiveId, int ActorId, string Server, string LocalRoot,
    string NetworkRoot, bool LocalNetworkMatched)
{
    /// <summary>Не допускает закрытые настроенные места хранения в случайную диагностику.</summary>
    public override string ToString() => nameof(NativeDocumentSaveArchive);
}

/// <summary>Разрешённые метаданные точного наблюдаемого сохранённого идентификатора; не подтверждают физическое содержимое.</summary>
public sealed record NativeDocumentSaveMetadata(NativeDocumentSaveArchive Archive, DocumentImageMetadata Image,
    int? MainImageId, DocumentPropertySnapshot Properties)
{
    /// <summary>Подавляет настроенные архивные места и подписи изображений и документов в случайной диагностике.</summary>
    public override string ToString() => nameof(NativeDocumentSaveMetadata);
}

/// <summary>Исходная SQL-граница реального сохранения, отдельная от промежуточного размещения, проверки файлов и обязательных продолжений.</summary>
/// <remarks>Persistence uses DataAccess with finite deadlines and no outer transaction/retry/DDL. Failed RPC preserves
/// actual output observations as uncertainty. Unknown/lost IDs are never correlated by title, date or file size.</remarks>
public interface INativeDocumentSaveRepository
{
    /// <summary>Явный поиск места сохранения через исходный RPC, который может запустить предварительную репликацию. Восстановление и проверки его не вызывают. Ошибка не относится к чистому чтению и не должна запускать автоматический повтор.</summary>
    Task<IReadOnlyList<NativeDocumentSaveArchive>> DiscoverArchivesAsync(int actorId, CancellationToken token);
    /// <summary>Читает текущего исполнителя и исходную пригодность локального архива; не создаёт Net, роль и общий ресурс.</summary>
    Task<NativeDocumentSaveArchive?> ReadArchiveAsync(int archiveId, int actorId, CancellationToken token);
    /// <summary>Повторно читает права, реквизиты и зафиксированные версии перед промежуточным размещением и перед единственной отправкой.</summary>
    Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token);
    /// <summary>Выполняет один исходный RPC изображения с доверенным именем независимо защищённого промежуточного файла.</summary>
    Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage,
        string ownedBasename, CancellationToken token);
    /// <summary>Читает только фактические известные идентификаторы журнала и текущие права; без изменений и выдуманной квитанции.</summary>
    Task<NativeDocumentSaveMetadata?> ReadCommittedAsync(DocumentSaveJournalEntry entry, CancellationToken token);
}

/// <summary>Независимое устойчивое подтверждение источника, удерживаемое исходным владельцем артефакта сохранения; не архивная квитанция.</summary>
public interface IDurableDocumentSaveArtifactVerifier
{
    /// <summary>Проверяет точный принадлежащий ему артефакт после промежуточного размещения, в том числе если сервер уже переместил архивный Temp.</summary>
    Task VerifyAsync(Guid operationId, DocumentSaveArtifact artifact, CancellationToken token);
}
