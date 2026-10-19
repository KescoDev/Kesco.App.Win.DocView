using System.Collections.Immutable;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Непрозрачный локальный импорт, подтверждённый пользователем; только технический поставщик сопоставляет его файлу.</summary>
/// <remarks>Selection grants no database authority. The picker/provider owns its finite lifetime and must
/// not treat an arbitrary browser value or page ID as a filesystem path.</remarks>
public sealed record EditingImportSelection(Guid Id);

/// <summary>Срок жизни явной регистрации локального импорта без раскрытия пути файловой системы.</summary>
/// <remarks>The desktop picker owns this value until its observed insert command finishes. Disposal
/// unregisters an unused token only; it never deletes the user's file or an Application-owned import lease.</remarks>
public interface IEditingImportRegistration : IDisposable
{
    /// <summary>Однократный выбор, переданный изолированному поставщику артефактов через InsertEditingPages.</summary>
    EditingImportSelection Selection { get; }
}

/// <summary>Проверенный неизменный рабочий источник или результат, принадлежащий ровно одному владельцу артефакта слоя приложения.</summary>
/// <remarks>Implementations own private files/streams/native workers; the Application borrows metadata only.
/// NativePages are normalized top-left extents, raster/TIFF pixels with optional independent DPI or PDF points at 72 DPI.
/// The adapter must retain the original orientation/boxes needed to map these units back during writing.
/// Editing sessions own borrowed preparation outputs; B13's separate preparation owner retains transferred
/// save outputs until a proven abort or required completion. ViewModels never own either lease.
/// SHA256 is integrity evidence, never logged content. Disposal has a finite adapter deadline, drains all
/// readers and deletes only its own uncommitted private files. No source archive file may be overwritten.</remarks>
public interface IEditingArtifactLease : IAsyncDisposable
{
    /// <summary>Постоянный непрозрачный идентификатор источника для графа страниц и истории; не является путём.</summary>
    Guid Id { get; }
    /// <summary>Ограниченные проверенные метаданные страниц без предварительного создания растров и миниатюр.</summary>
    ImmutableArray<EditingPageGeometry> NativePages { get; }
    /// <summary>Первоначальный поддерживаемый формат вывода; для импортированных растров обычно выбирается TIFF.</summary>
    EditingOutputFormat PreferredOutput { get; }
    /// <summary>Длина проверенного неизменного рабочего снимка, а не оценка размера результата.</summary>
    long Bytes { get; }
    /// <summary>Ровно 64 шестнадцатеричных символа SHA-256 закрытого снимка источника данного заимствования.</summary>
    string Sha256 { get; }
}

/// <summary>Подготовка рабочей копии и локальный импорт, отделённые от предметного состояния и страниц.</summary>
/// <remarks>Each successful call transfers one lease to the caller. Failure/cancellation cleans its own
/// partial snapshot and returns no lease. Copy and inspection must be asynchronous/worker-isolated with
/// finite deadlines and bounded buffers; metadata inspection never rasterizes every page.</remarks>
public interface IEditingArtifactProvider
{
    /// <summary>Копирует и проверяет точный разрешённый архивный источник, не меняя оригинал.</summary>
    /// <remarks>Application rechecks the database baseline after preparation; this method does not grant save permission.</remarks>
    Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token);
    /// <summary>Принимает явный выбор из диалога и подготавливает один неизменный импортированный источник.</summary>
    Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token);
}

/// <summary>Просмотр ограниченного размера средствами формата из неизменного источника редактирования; исходное архивное содержимое доступно только для чтения.</summary>
/// <remarks>Application revalidates authority before/after this call. Adapter accepts only its own borrowed lease,
/// resolves opaque identity privately and owns/cancels/drains its process/read registration. One successful result
/// transfers only a bounded BGRA display buffer; Application may retain/borrow it as immutable cached pixels.
/// Consumers must not mutate the returned Pixels. This is not encoded output or a persistence receipt.</remarks>
public interface IEditingArtifactRenderer
{
    /// <summary>Отрисовывает одну исходную страницу с физической обрезкой, отражением и поворотом, а не весь документ.</summary>
    /// <remarks>Annotations is detached current state when hydrated. A modified layer set must be rendered faithfully
    /// or explicitly rejected; returning unedited source pixels as a successful draft rendition is forbidden.
    /// AnnotationView is window-local captured visibility only; it never changes output/removal or authority.</remarks>
    Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView annotationView,
        int maxWidth, int maxHeight, CancellationToken token);
}

/// <summary>Необязательный контракт подтверждения физического источника для повторного использования пикселей черновика; без него кэширование запрещено.</summary>
public interface IEditingArtifactCacheValidator
{
    /// <summary>Подтверждает контрольные сведения точного действующего неизменного источника при чтении под управлением адаптера и в пределах срока вызывающей стороны.</summary>
    /// <remarks>Never grants current DB authority. Return false for unknown/platform-unsupported evidence;
    /// propagate cancellation and errors. Caller owns the lease throughout rendering/publication and rechecks
    /// authorization independently. Implementations must not infer a seal solely from a filename or old hash.</remarks>
    Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token);
}

/// <summary>Зафиксированный типизированный запрос единственному обработчику редактирования; не содержит обработчиков и объектов интерфейса.</summary>
public abstract record EditingRequest;
/// <summary>Читает закрытое состояние графа без получения пикселей и предоставления текущих полномочий.</summary>
public sealed record ReadEditingState : EditingRequest;
/// <summary>Подготавливает повороты только видимых физических страниц в той же управляемой последовательной очереди.</summary>
public sealed record PrepareEditingThumbnails(ImmutableArray<Guid> Pages, long ExpectedRevision, bool Refresh = false) : EditingRequest, IEditingRevisionRequest;
/// <summary>Проверяет отзыв доступа и внешние изменения, не меняя граф страниц.</summary>
public sealed record RevalidateEditing : EditingRequest
{
    /// <summary>Явное обновление или уведомление о содержимом документа аннулирует разреженные повороты; уведомления только о сообщениях сохраняют пиксели основы.</summary>
    public bool RefreshThumbnails { get; init; } = true;
}
/// <summary>Просмотр точных графа и страницы; изменившаяся версия отклоняется до выдачи пикселей.</summary>
public sealed record RenderEditingPage(Guid Page, long ExpectedRevision, int MaxWidth, int MaxHeight, EditingAnnotationView? AnnotationView = null,
    DocumentRenderPurpose Purpose = DocumentRenderPurpose.Page) : EditingRequest, IEditingRevisionRequest
{
    /// <summary>Необязательная детальная область исходного разрешения внутри обрезки графа; не меняет состояние страницы и результат.</summary>
    public EditingRectangle? SourceRegion { get; init; }
    /// <summary>Явное пользовательское обновление пропускает повторное использование представления, сохраняя проверки источника.</summary>
    public bool ForceRefresh { get; init; }
}
/// <summary>Пакет физических поворотов на четверть оборота, отдельный от поворота отображения.</summary>
public sealed record RotateEditingPages(ImmutableArray<Guid> Pages, int ClockwiseQuarterTurns) : EditingRequest;
/// <summary>Переключает исходные горизонтальные оси одним действием выбранных страниц.</summary>
public sealed record FlipEditingPagesHorizontal(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Переключает исходные вертикальные оси одним действием выбранных страниц.</summary>
public sealed record FlipEditingPagesVertical(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Задаёт прямоугольник источника только для точной версии графа, использованной при показе выделения.</summary>
/// <remarks>The single-writer session rejects stale capture before mutation; caller must recapture after
/// another view changes the graph. Source units/integral raster rules remain Domain-owned, without dispatch rounding.</remarks>
public sealed record CropEditingPage(Guid Page, long ExpectedRevision, EditingRectangle Crop) : EditingRequest, IEditingRevisionRequest;
/// <summary>Восстанавливает исходные границы, сохраняя ориентацию и цвет.</summary>
public sealed record UncropEditingPages(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Исключает выбранные страницы из вывода, допуская обратимое опустошение графа.</summary>
public sealed record DeleteEditingPages(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Повторно включает мягко удалённые страницы на сохранённых местах.</summary>
public sealed record RestoreEditingPages(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Меняет включённую страницу местами с соседней включённой страницей в выбранном направлении.</summary>
public sealed record ShiftEditingPage(Guid Page, int Direction) : EditingRequest;
/// <summary>Явное намерение преобразования; подготовка должна отдельно проверить точность и поддержку.</summary>
public sealed record ColorEditingPages(ImmutableArray<Guid> Pages, EditingColorMode Color) : EditingRequest;
/// <summary>Сохранённый выбор вывода с возможностью отмены; не создаёт и не публикует файл.</summary>
public sealed record ChangeEditingOutput(EditingOutputFormat Format) : EditingRequest;
/// <summary>Один зафиксированный проверенный набор настроек и формат документа; устаревшая версия не может перенаправить подтверждение диалога.</summary>
/// <remarks>Handled by the same access-checked single-writer queue and Domain page/history delta. This does not
/// prepare/persist a file or apply options to any other document owner; no checked value may be inferred from null.</remarks>
public sealed record ApplyEditingOutputOptions(ImmutableArray<Guid> Pages, long ExpectedRevision,
    EditingOutputOptions Options) : EditingRequest, IEditingRevisionRequest;
/// <summary>Подготавливает зафиксированный локальный импорт и вставляет выбранные исходные индексы единым действием.</summary>
/// <remarks>Indices are zero-based, unique and retained in the captured user order; empty means all inspected pages.
/// The provider selection remains opaque. A failed/denied insertion releases only the newly prepared lease.</remarks>
public sealed record InsertEditingPages(EditingImportSelection Source, ImmutableArray<int> SourceIndices, Guid? Before = null) : EditingRequest;
/// <summary>Отменяет одно сохранённое целое действие после проверки текущего разрешения физического редактирования.</summary>
public sealed record UndoEditing : EditingRequest;
/// <summary>Повторяет одно сохранённое целое действие после проверки текущего разрешения физического редактирования.</summary>
public sealed record RedoEditing : EditingRequest;

/// <summary>Условное закрытие допуска только через реестр, последовательно с принятыми изменениями, без гонки с чтением снимка.</summary>
internal sealed record CloseEditingOwner(long ExpectedRevision, bool DiscardDraft) : EditingRequest;

/// <summary>Результат принятого запроса; изменение закрытого графа намеренно отделено от серверного сохранения.</summary>
public enum EditingRequestOutcome
{
    /// <summary>Граф изменился; отмена после точки применения не может сообщить, что ничего не произошло.</summary>
    Applied,
    /// <summary>Граф не изменился, в том числе при чтении состояния или равнозначной операции.</summary>
    Unchanged,
    /// <summary>Текущее исходное состояние или возможность запрещают дальнейшие изменения; черновик сохраняется.</summary>
    Unavailable,
    /// <summary>Граф изменился после проверки закрытия или отказа от правок; требуется новое решение без отбрасывания графа.</summary>
    StateChanged,
    /// <summary>Владелец с правками требует явного сохранения, отказа или отмены; закрытие не принято.</summary>
    DraftDecisionRequired,
    /// <summary>Ограниченная очередь заполнена; запрос не был принят.</summary>
    Busy,
    /// <summary>Пользовательская отмена замечена до любого изменения графа.</summary>
    Cancelled,
    /// <summary>Срок операции истёк до изменения графа.</summary>
    TimedOut,
    /// <summary>Владелец закрывается или закрыт; запрос не изменил граф.</summary>
    Closed,
    /// <summary>Неверные входные данные или ошибка зависимости оставили граф неизменным.</summary>
    Failed
}

/// <summary>Отделённый закрытый черновик и текущая доступность; ни одно поле не является квитанцией серверного сохранения.</summary>
public sealed record DocumentEditingViewSnapshot(DocumentEditingSnapshot Graph, DocumentEditingAvailability Availability);
/// <summary>Завершение одного управляемого запроса очереди; безопасная ошибка не содержит имён файлов, содержимого и подробностей поставщика.</summary>
/// <remarks>Rejected queue requests may have no snapshot. Consumers retain their last known state in that case.</remarks>
/// <param name="Outcome">Actual apply/rejection result; cancellation after apply cannot claim no mutation.</param>
/// <param name="State">Detached private metadata at this queue position, when available.</param>
/// <param name="Error">Sanitized user-facing refusal/failure text, without provider/content details.</param>
/// <param name="StateVersion">Local publication version shared with view notifications; not database/save authority.</param>
/// <param name="Rendered">Borrowed immutable display buffer only for a successful authorized render; never included in view-state broadcasts.</param>
/// <param name="Prepared">Opaque native preparation descriptor; the session retains the file lease and dirty state.</param>
public sealed record EditingRequestResult(EditingRequestOutcome Outcome, DocumentEditingViewSnapshot? State = null, string? Error = null,
    long StateVersion = 0, EditingRenderedPage? Rendered = null, EditingPreparedOutput? Prepared = null)
{
    /// <summary>Ограниченные сведения допуска миниатюры; только в закрытом результате, не в уведомлениях графа.</summary>
    public EditingThumbnailFailure? ThumbnailFailure { get; init; }
    /// <summary>Полное закрытое чтение метаданных групп; null означает недоступность или отсутствие запроса, а не успешный пустой каталог.</summary>
    /// <remarks>Labels are document content and never enter state broadcasts, operational logs or write permission decisions.</remarks>
    public ImmutableHashSet<string>? AnnotationGroups { get; init; }
    /// <summary>Закрытый результат между реестром и сеансом; не входит в уведомления представления и общие запросы интерфейса.</summary>
    internal DocumentStampCommitResult? StampCommit { get; init; }
    /// <summary>Внутренний результат сохранения; получатель подготовки уже владеет этим заимствованием, которое не рассылается представлениям.</summary>
    internal IEditingArtifactLease? SavePrepared { get; init; }
    internal IEditingArtifactLease? DownloadPrepared { get; init; }
    internal byte[]? StampCrop { get; init; }
    /// <summary>Замкнутый набор внутренних ошибок подготовки, без исходного сообщения поставщика и изменения контракта ошибок SQL.</summary>
    internal DocumentSaveIssue? SaveIssue { get; init; }
}

/// <summary>Безопасные правила повторной попытки без текста декодера, путей и исходных пикселей.</summary>
public sealed record EditingThumbnailFailure(string Code, bool Terminal, bool ArtifactWide)
{
    /// <summary>Классифицирует только постоянные типизированные отказы. Неизвестные и транспортные ошибки остаются временными.</summary>
    public static EditingThumbnailFailure Classify(Exception error) => error switch
    {
        ThumbnailRenderException { Code: "IntegrityViolation" or "AccessDenied" } value => new(value.Code, true, true),
        ThumbnailRenderException { Code: "UnsupportedContent" or "Unsupported" or "PageRange" } value => new(value.Code, true, false),
        InvalidDataException => new("InvalidFrameOrAcknowledgement", true, true),
        NotSupportedException => new("UnsupportedRenderer", true, true),
        _ => new("TransientFailure", false, false)
    };
}

/// <summary>Один разрешённый просмотр черновика, связанный с постоянным идентификатором страницы и точной локальной версией графа.</summary>
/// <remarks>Caller borrows immutable pixels; an enabled bounded cache may retain the same buffer. Frame.PageCount describes its source artifact, while IncludedPages describes
/// the output draft. Geometry uses the cropped/oriented native units; pixels never constitute saved content.</remarks>
public sealed record EditingRenderedPage(Guid Page, long GraphRevision, int IncludedPages, EditingPageGeometry Geometry, PageFrame Frame)
{
    /// <summary>Принятая детальная область исходного разрешения; null обозначает обычный обзор всей страницы.</summary>
    public EditingRectangle? SourceRegion { get; init; }
}
