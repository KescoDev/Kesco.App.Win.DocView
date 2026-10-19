using DocView.Domain;

namespace DocView.Application;

/// <summary>Точная неизменная связь запроса с элементом, общая для владельцев артефакта и назначения.</summary>
/// <remarks>Do not log the request: its reason and naming metadata contain document/user content.
/// The workflow creates this binding; successful leases must return this same request and plan item.</remarks>
public sealed record DiskOutputPreparationRequest(DiskOutputRequest Request, OutputPlanItem Item);

/// <summary>Успешная передача источника или безопасный отказ до окончательной публикации; неполная передача не допускается.</summary>
public sealed class DiskOutputPreparation<T> where T : class
{
    private DiskOutputPreparation(T? lease, DiskOutputIssue issue) { Lease = lease; Issue = issue; }
    /// <summary>Источник во владении получателя при успехе; получатель обязан освободить его даже при неверных метаданных.</summary>
    public T? Lease { get; }
    /// <summary>None только при успешной передаче; пути и исходные исключения зависимостей исключены.</summary>
    public DiskOutputIssue Issue { get; }
    /// <summary>Передаёт готовый источник; прежний владелец больше не может очищать его без ведома операции.</summary>
    public static DiskOutputPreparation<T> Completed(T lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        return new(lease, DiskOutputIssue.None);
    }
    /// <summary>Отклоняет подготовку без передачи ресурсов и без заявления о результате вывода.</summary>
    public static DiskOutputPreparation<T> Refused(DiskOutputIssue issue)
    {
        if (!Enum.IsDefined(issue) || issue is DiskOutputIssue.None or DiskOutputIssue.PublicationUnconfirmed)
            throw new ArgumentException("Invalid disk preparation refusal.");
        _ = DiskPublicationOutcome.WithoutPublication(issue == DiskOutputIssue.Cancelled ? DiskOutputStatus.Cancelled : DiskOutputStatus.Failed, issue);
        return new(null, issue);
    }
}

/// <summary>Подтверждение от внешнего владельца прежнего аудита и подготовки отметки; данная операция его не записывает.</summary>
/// <remarks>A positive existing LogDownload identity and real archive IDs must describe the leased marked
/// artifact and its exact preparation request. These values are not a statement that Application executed SQL.</remarks>
public sealed record DiskArchivePreparation(int DocumentId, int ImageId, int LogDownloadId);

/// <summary>Заимствование уже готового артефакта вывода; не реализация обработки изображений и не буфер целого файла.</summary>
/// <remarks>For B12/B13, the integration owner holds its existing artifact lease through publication and
/// translates ReleaseAsync into release of that hold. The source/editor resource itself must not be deleted.
/// Properties are immutable completed metadata, contain no I/O and remain readable throughout the borrow.</remarks>
public interface IDiskOutputArtifactLease
{
    /// <summary>Точные запрос и элемент плана, использованные для готового результата, включая причину и назначение.</summary>
    DiskOutputPreparationRequest Preparation { get; }
    /// <summary>Готовая ненулевая длина в байтах; публикация передаёт поток или переименовывает через адаптер, а не интерфейс.</summary>
    long Length { get; }
    /// <summary>Требуется только для архивного вывода; локальные файлы не должны содержать выдуманный архивный допуск.</summary>
    DiskArchivePreparation? ArchivePreparation { get; }
    /// <summary>Идемпотентно освобождает только принадлежащие временные ресурсы и удержания, в том числе после успешной публикации.</summary>
    /// <remarks>Must never delete the published target; observe this independent finite cleanup token.
    /// If publication moves a temporary file, its cleanup owner must relinquish that temporary path.</remarks>
    ValueTask ReleaseAsync(CancellationToken cancellationToken);
}

/// <summary>Получает готовые артефакты у существующего владельца подготовки; не создаёт нового средства отрисовки и интерфейса аудита БД.</summary>
public interface IDiskOutputArtifactSource
{
    /// <summary>Передаёт один готовый источник либо возвращает типизированный отказ без окончательного результата вывода.</summary>
    /// <remarks>The integration owner prepares archive audit/mark prerequisites beforehand. Exceptions or
    /// cancellation before successful transfer require this port to clean up its own resources. Observe the
    /// token and a finite underlying timeout; no whole-document UI buffering or fire-and-forget work.</remarks>
    ValueTask<DiskOutputPreparation<IDiskOutputArtifactLease>> AcquireAsync(
        DiskOutputPreparationRequest preparation, CancellationToken cancellationToken);
}

/// <summary>Читает текущие наблюдения через существующего владельца источника, не задавая SQL и записи аудита.</summary>
public interface IDiskOutputReleaseFacts
{
    /// <summary>Возвращает ровно одну текущую строку зафиксированного элемента с поддержкой точных параметров и текущими правами.</summary>
    /// <remarks>No fallback to captured rights. The owner must retain source leases and use finite cancellable
    /// I/O; an unavailable/timed-out read must not masquerade as an empty successful authorization.</remarks>
    ValueTask<OutputFactsReadResult> ReadAsync(OutputPlanItem item, CancellationToken cancellationToken);
}

/// <summary>Окончательное наблюдение полномочий под управлением операции, передаваемое публикатору назначения.</summary>
public interface IDiskOutputReleaseGuard
{
    /// <summary>Возвращает None, только если точный источник, права Download и поддержка всё ещё действуют.</summary>
    /// <remarks>Publisher calls after its last destination/collision I/O, immediately before the final effect.
    /// Any retry that repeats collision I/O requires another review. Reviews must be sequential, awaited and
    /// fully complete before PublishAsync returns. Never publish on a refusal or exception.</remarks>
    ValueTask<DiskOutputIssue> ReviewAsync(CancellationToken cancellationToken);
}

/// <summary>Подготовленное резервирование назначения и разрешения совпадения имён; готовым окончательным результатом ещё не владеет.</summary>
public interface IDiskOutputDestinationLease
{
    /// <summary>Точная связь запроса и элемента для проверки назначения и выбора имени копии.</summary>
    DiskOutputPreparationRequest Preparation { get; }
    /// <summary>Публикует только готовый артефакт после завершающей проверки, возвращая фактический результат действия.</summary>
    /// <remarks>CopyName must resolve races without overwriting an unrelated target. Return Published even if
    /// cancellation arrives after confirmation. Return Cancelled/Failed only with a known lack of completed
    /// publication. For remote commit acknowledgement loss return Unknown with PublicationUnconfirmed, and
    /// retain enough owner metadata for explicit reconciliation. Do not infer success from File.Exists.
    /// A non-cancellation guard refusal must be returned as Failed with that exact guard issue, never hidden
    /// as a successful/skipped empty operation. No batch, cross-volume or filesystem/SQL atomicity is promised.
    /// Observe the finite token and native
    /// deadline, await all workers. After entering this method an escaping exception cannot prove no effect.</remarks>
    ValueTask<DiskPublicationOutcome> PublishAsync(IDiskOutputArtifactLease artifact,
        IDiskOutputReleaseGuard releaseGuard, CancellationToken cancellationToken);
    /// <summary>Идемпотентно освобождает временные резервирования и дескрипторы, но не опубликованный файл.</summary>
    /// <remarks>Observe the independent cleanup token; failures must be surfaced without undoing a receipt.</remarks>
    ValueTask ReleaseAsync(CancellationToken cancellationToken);
}

/// <summary>Платформенная граница публикации; эта часть слоя приложения не предоставляет рабочего адаптера файловой системы.</summary>
public interface IDiskOutputPublisher
{
    /// <summary>Проверяет назначение и подготавливает решение при совпадении имён, не публикуя байты документа.</summary>
    /// <remarks>Paths, Windows naming policy, bounded _copy_N probing and destination staging belong here.
    /// Success transfers one lease; on cancellation/exception before transfer the port cleans its own
    /// reservations. Preparation must not truncate/delete the final target. Every real I/O is finite/cancellable.</remarks>
    ValueTask<DiskOutputPreparation<IDiskOutputDestinationLease>> PrepareAsync(
        DiskOutputPreparationRequest preparation, CancellationToken cancellationToken);
}
