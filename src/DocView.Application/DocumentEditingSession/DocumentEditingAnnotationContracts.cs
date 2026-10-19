using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Проверка аннотаций выбранной страницы за границей неуправляемого кода и артефакта.</summary>
/// <remarks>Application borrows the lease and awaits one bounded cancellable call away from the UI. The adapter
/// owns/drains native readers/workers. Result contains only portable metadata, no tag/DIB buffers, handles or
/// paths. Unavailable/oversized/incomplete content is explicit opaque metadata or a safe failure, never an
/// invented empty page. Reading grants no current write permission or output/render capability.</remarks>
public interface IEditingArtifactAnnotationReader
{
    /// <summary>Проверяет только исходную страницу в её собственном формате, пока принадлежащий владельцу неизменный источник остаётся заимствованным.</summary>
    Task<EditingAnnotationInspection> ReadAnnotationsAsync(IEditingArtifactLease source, EditingPage page, CancellationToken token);
}

/// <summary>Явный каталог групп одного заимствованного артефакта, содержащий только метаданные; загруженные исходные подписи проверяются отдельно.</summary>
/// <remarks>Used only by the document-wide visibility dialog, never by viewport prefetch. Includes recoverable
/// deleted pages; Application substitutes current hydrated marks instead of collecting their source labels. Provider owns bounded native IO,
/// cancellation/deadline, complete-result validation and readers; no pixel, text or resource ownership transfers.</remarks>
public interface IEditingArtifactAnnotationGroupReader
{
    /// <summary>Возвращает все различные непустые подписи авторов с порядковым сравнением либо ошибку без передачи неполного каталога.</summary>
    /// <param name="source">Borrowed immutable artifact; its owner retains and drains file/native lifetime.</param>
    /// <param name="pages">Captured graph pages from this artifact, including recoverable excluded pages.</param>
    /// <param name="hydratedPages">Source labels on these IDs are validated but not collected; Application uses current draft marks instead.</param>
    /// <param name="token">Owner/caller deadline and cancellation; no partial result transfers on cancellation.</param>
    Task<ImmutableHashSet<string>> ReadAnnotationGroupsAsync(IEditingArtifactLease source, ImmutableArray<EditingPage> pages,
        ImmutableHashSet<Guid> hydratedPages, CancellationToken token);
}

/// <summary>Имя текущего подтверждённого сотрудника для указания автора аннотаций по исходным правилам.</summary>
/// <remarks>Group is the Russian short name (legacy Employee.ShortName), not a secret/capability. It must never
/// be logged. Substitution and work-folder ownership do not change this actor. Missing identity denies an edit.</remarks>
public sealed record EditingAnnotationAuthor(int EmployeeId, string? Group);

/// <summary>Текущий подтверждённый автор аннотаций, отдельный от строк фильтра и групп, переданных интерфейсом.</summary>
/// <remarks>Provider uses the authenticated session, no UI-selected employee. Application owns each returned
/// task and finite deadline, does not capture a Dispatcher, and rechecks image permissions after this read.</remarks>
public interface IEditingAnnotationAuthorReader
{
    /// <summary>Возвращает подтверждённого исполнителя либо null, если у сеанса нет допустимого идентификатора сотрудника.</summary>
    Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token);
}

/// <summary>Зафиксированная локальная версия графа для действий окон и слоёв; не является версией БД.</summary>
public interface IEditingRevisionRequest
{
    /// <summary>Отклоняет устаревшее окно или действие до замены новой отметки или выбора другого источника.</summary>
    long ExpectedRevision { get; }
}

/// <summary>Отложенная проверка выбранной страницы без изменения признака правок и истории отмены; байты остаются в принадлежащем владельцу артефакте.</summary>
public sealed record ReadEditingAnnotations(Guid Page, long ExpectedRevision) : EditingRequest, IEditingRevisionRequest;
/// <summary>Явное чтение групп всего документа последовательно с правками, импортом и историей; не загружает страницы и не меняет версию графа.</summary>
public sealed record ReadEditingAnnotationGroups(long ExpectedRevision) : EditingRequest, IEditingRevisionRequest;
/// <summary>Явные метаданные нового оформления; текущую группу предоставляет слой приложения, а не текст интерфейса в качестве полномочий.</summary>
public sealed record AddEditingAnnotation(Guid Page, long ExpectedRevision, EditingAnnotation Mark) : EditingRequest, IEditingRevisionRequest;
/// <summary>Полное подтверждённое изменение стиля; зафиксированная версия защищает действие другого окна от перезаписи.</summary>
public sealed record EditEditingAnnotation(Guid Page, long ExpectedRevision, EditingAnnotation Mark) : EditingRequest, IEditingRevisionRequest;
/// <summary>Перемещает или меняет размер известной аннотации в исходных единицах, сохраняя группу автора.</summary>
public sealed record MoveEditingAnnotation(Guid Page, long ExpectedRevision, Guid Mark, EditingRectangle Bounds) : EditingRequest, IEditingRevisionRequest;
/// <summary>Явное обратимое удаление, не связанное с видимостью в просмотрщике.</summary>
public sealed record RemoveEditingAnnotations(Guid Page, long ExpectedRevision, ImmutableArray<Guid> Marks) : EditingRequest, IEditingRevisionRequest;
/// <summary>Единым действием задаёт вывод аннотаций выбранных страниц; не пишет файл и не скрывает слои неявно.</summary>
public sealed record ChangeEditingAnnotationOutput(ImmutableArray<Guid> Pages, EditingAnnotationOutput Output) : EditingRequest;
/// <summary>Единым действием выбирает Burn или Remove для штампов выбранных страниц, не заявляя об изменении строк штампов в БД.</summary>
public sealed record ChangeEditingStampOutput(ImmutableArray<Guid> Pages, EditingStampOutput Output) : EditingRequest;
