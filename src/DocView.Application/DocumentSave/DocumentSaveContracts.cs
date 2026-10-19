using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Зафиксированный источник сохранения файла; реализации удерживают его точное происхождение чтения и неизменное исходное состояние.</summary>
public abstract record DocumentSaveSource;
/// <summary>Зафиксированные черновик и версия редактора; подготовка сохранения должна резервировать его владельца, а не получать более поздний граф.</summary>
public sealed record EditingDocumentSaveSource(Guid DraftId, long GraphRevision, DocumentEditingAccess Baseline) : DocumentSaveSource;
/// <summary>Явно зарегистрированный клиентский файл; выбор не даёт архивных полномочий и разрешения удалить файл.</summary>
public sealed record LocalDocumentSaveSource(EditingImportSelection Selection) : DocumentSaveSource;

/// <summary>Заимствованный неизменный артефакт остатка для отдельного условного второго сохранения только на стенде.</summary>
/// <remarks>Only the actual remainder owner can lend the file to its pinned request. These scalar fields
/// grant no lease, native RPC, source cleanup or checkpoint authority; native/local replacement is rejected.</remarks>
public sealed record PreparedRemainderDocumentSaveSource(Guid FirstOperationId, DocumentSaveArtifact Artifact,
    DocumentEditingAccess Baseline) : DocumentSaveSource
{
    /// <summary>Исключает метаданные источника и контрольные отпечатки из случайной диагностики.</summary>
    public override string ToString() => nameof(PreparedRemainderDocumentSaveSource);
}

/// <summary>Независимое сопоставление зафиксированного исходного состояния для допуска и распределения сохранения, без повторного открытия редактора и выдачи доступа к файлу.</summary>
public static class DocumentSaveSources
{
    /// <summary>Возвращает исходное зарегистрированное получение для необработанного или общего отредактированного факса, но не сохранённое архивное исходное состояние.</summary>
    public static AcquiredFaxDocumentSaveSource? CapturedAcquisition(this DocumentSaveSource source) => source switch
    {
        AcquiredFaxDocumentSaveSource acquisition => acquisition,
        EditedAcquiredFaxDocumentSaveSource edited => edited.Acquisition,
        _ => null
    };
    /// <summary>Возвращает уже зафиксированные сведения редактирования общих источников или подготовленного остатка; у ввода из диалога выбора их нет.</summary>
    public static DocumentEditingAccess? CapturedEditingBaseline(this DocumentSaveSource source) => source switch
    {
        EditingDocumentSaveSource editing => editing.Baseline,
        PreparedRemainderDocumentSaveSource prepared => prepared.Baseline,
        _ => null
    };
}

/// <summary>Зафиксированная цель прямой связи для завершения с сохранённым идентификатором; без выдуманного идентификатора исходного документа.</summary>
public sealed record DocumentSaveLink(DocumentLinkScope Target, DocumentPropertySnapshot Baseline,
    CatalogLinkDirection Direction, int? FieldId);
/// <summary>Зафиксированный идентификатор полученного факса, отдельный от идентификатора изображения и владения физическим источником.</summary>
public sealed record DocumentSaveFax(int FaxId, bool Incoming);

/// <summary>Неизменное принятое действие пользователя; идентификатор операции обозначает локальное восстановление, а не серверную идемпотентность.</summary>
/// <remarks>PII in Properties stays in the owned draft and never enters the recovery journal or operational log.
/// The root owns the task; preparation obtains a source lease for the exact captured revision.</remarks>
public sealed record DocumentSaveRequest(Guid OperationId, int ActorId, DocumentReadContext? DestinationOrigin,
    DocumentPropertySnapshot? DestinationBaseline,
    DocumentSaveSource Source, DocumentSaveIntent Intent, DocumentSaveSelection Selection, ImmutableArray<DocumentSaveLink> Links,
    DocumentSaveFax? Fax, ImmutableArray<DocumentPropertyIssue> Confirmations)
{
    /// <summary>Необязательный точный отпечаток получения, сохраняемый в существующем журнале до отправки; не токен разрешения.</summary>
    public string? AcquisitionFingerprint { get; init; }
    /// <summary>Необязательные ограниченные защищённые исходные данные для перезапуска прежнего владельца; без открытых имён источников и содержимого.</summary>
    public string? AcquisitionRecoveryEnvelope { get; init; }
    /// <summary>Явные зафиксированные действия после сохранения; при отсутствии фиксации необязательные действия не угадываются и не запускаются.</summary>
    public DocumentSavePostSaveOptions? PostSave { get; init; }

    /// <summary>Известные обязательные действия завершения; необязательное продолжение интерфейса не отменяет эти обязанности.</summary>
    public DocumentSaveRequiredSteps Required => DocumentSaveRequiredSteps.PropertiesAndPersons |
        (Links.IsEmpty ? DocumentSaveRequiredSteps.None : DocumentSaveRequiredSteps.Links) |
        (Fax is null ? DocumentSaveRequiredSteps.None : DocumentSaveRequiredSteps.FaxAssociation);

    /// <summary>Отклоняет неверные идентификаторы и смешанное происхождение до допуска в очередь, без ввода-вывода.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Source); ArgumentNullException.ThrowIfNull(Intent); Intent.Validate();
        if (!DocumentSaveAcquisitionCorrelation.Valid(AcquisitionFingerprint)) throw new ArgumentException("Invalid acquisition correlation.");
        if (!DocumentSaveAcquisitionCorrelation.ValidEnvelope(AcquisitionRecoveryEnvelope) || AcquisitionRecoveryEnvelope is not null && AcquisitionFingerprint is null)
            throw new ArgumentException("Invalid protected acquisition capture.");
        ArgumentNullException.ThrowIfNull(Selection); Selection.Validate();
        PostSave?.Validate();
        if (Selection.RetainPageRemainder && (Source is not EditingDocumentSaveSource ||
            Intent.Mode is DocumentSaveMode.ReplaceImage or DocumentSaveMode.CopyImage))
            throw new ArgumentException("This save route cannot own a page remainder.");
        if (OperationId == Guid.Empty || ActorId <= 0 || Links.IsDefault || Links.Length > 1024 ||
            Links.Any(x => x is null || x.Target is null || x.Target.Origin is null || x.Target.DocumentId <= 0 ||
                x.Baseline is null || x.Baseline.DocumentId != x.Target.DocumentId || x.Baseline.ActorId != ActorId ||
                x.Direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results) || x.FieldId is <= 0) ||
            Links.Distinct().Count() != Links.Length || Confirmations.IsDefault ||
            Confirmations.Any(x => !Enum.IsDefined(x)) || Fax is { FaxId: <= 0 } ||
            (Intent.DocumentId is not null ? DestinationOrigin is null || DestinationBaseline is null ||
                DestinationBaseline.DocumentId != Intent.DocumentId || DestinationBaseline.ActorId != ActorId : DestinationBaseline is not null))
            throw new ArgumentException("Invalid captured save request.");
        if (PostSave is { ReturnToSource: true } && !Links.IsEmpty)
            throw new ArgumentException("The source-only continuation does not dispatch desktop links.");
        switch (Source)
        {
            case AcquiredFaxDocumentSaveSource acquisition:
                acquisition.Validate();
                if (acquisition.SourceId == OperationId || acquisition.Capture.Facts.ActorId != ActorId ||
                    acquisition.Capture.Facts.Fax != Fax ||
                    acquisition.Capture.Facts.Origin is SimulatorDocumentContext && acquisition.Capture.Facts.Origin != DestinationOrigin ||
                    acquisition.Capture.Facts.Origin is not SimulatorDocumentContext && DestinationOrigin is SimulatorDocumentContext ||
                    Intent.Mode is DocumentSaveMode.ReplaceImage or DocumentSaveMode.CopyImage ||
                    !Selection.EditingPages.IsEmpty)
                    throw new ArgumentException("Invalid acquired-fax source binding.");
                break;
            case EditedAcquiredFaxDocumentSaveSource editedFax:
                editedFax.Validate();
                var originalFax = editedFax.Acquisition;
                if (originalFax.SourceId == OperationId || editedFax.DraftId == OperationId ||
                    originalFax.Capture.Facts.ActorId != ActorId || originalFax.Capture.Facts.Fax != Fax ||
                    originalFax.Capture.Facts.Origin is SimulatorDocumentContext && originalFax.Capture.Facts.Origin != DestinationOrigin ||
                    originalFax.Capture.Facts.Origin is not SimulatorDocumentContext && DestinationOrigin is SimulatorDocumentContext ||
                    Intent.Mode is DocumentSaveMode.ReplaceImage or DocumentSaveMode.CopyImage ||
                    !Selection.ClientPageIndices.IsEmpty || !Selection.EditingPages.IsEmpty || Selection.Fragment is not null || Selection.RetainPageRemainder)
                    throw new ArgumentException("Edited fax requires exact SaveAll acquisition binding.");
                break;
            case EditingDocumentSaveSource edit when edit.DraftId != Guid.Empty && edit.GraphRevision >= 0 &&
                edit.Baseline is not null && edit.Baseline.Properties.ActorId == ActorId:
                if (!Selection.ClientPageIndices.IsEmpty) throw new ArgumentException("An editing source requires stable page identities.");
                if (Intent.Mode == DocumentSaveMode.ReplaceImage &&
                    (edit.Baseline.Image.ImageId != Intent.ImageId || edit.Baseline.Image.DocumentId != Intent.DocumentId))
                    throw new ArgumentException("Replacement must target its captured source.");
                break;
            case LocalDocumentSaveSource local when local.Selection is { Id: var id } && id != Guid.Empty:
                if (!Selection.EditingPages.IsEmpty) throw new ArgumentException("A client source requires inspected source indices.");
                if (Intent.Mode == DocumentSaveMode.ReplaceImage) throw new ArgumentException("Replacement needs a full captured archive baseline.");
                break;
            case PreparedRemainderDocumentSaveSource prepared when prepared.FirstOperationId != Guid.Empty &&
                prepared.FirstOperationId != OperationId && prepared.Baseline is { Origin: SimulatorDocumentContext, Image: not null, Properties: not null } baseline:
                ArgumentNullException.ThrowIfNull(prepared.Artifact);
                prepared.Artifact.Validate();
                if (Intent.Mode != DocumentSaveMode.ReplaceImage || DestinationOrigin != baseline.Origin ||
                    baseline.Properties.ActorId != ActorId || baseline.Image.DocumentId != Intent.DocumentId ||
                    baseline.Image.ImageId != Intent.ImageId || baseline.Properties.DocumentId != baseline.Image.DocumentId ||
                    DestinationBaseline is null || !baseline.Properties.HasSameRevision(DestinationBaseline) ||
                    Selection.Format != prepared.Artifact.Format || !Selection.EditingPages.IsEmpty || !Selection.ClientPageIndices.IsEmpty ||
                    Selection.Options is not null || Selection.Fragment is not null || !Links.IsEmpty || Fax is not null || PostSave is not null)
                    throw new ArgumentException("Invalid stand remainder replacement binding.");
                break;
            default: throw new ArgumentException("Invalid captured save source.");
        }
    }
}

/// <summary>Текущая возможность сервера и проверка источника; предварительная проверка сама по себе не гарантирует атомарную замену.</summary>
public sealed record DocumentSaveAdmission(DocumentSaveIssue Issue, bool ServerFileAvailable, bool AtomicReplacementAvailable,
    ImmutableArray<DocumentPropertyIssue> RequiredConfirmations, DocumentSaveBackend Backend)
{
    /// <summary>Проверяет явные возможности и подтверждения точно проверенного неизменного запроса.</summary>
    public DocumentSaveIssue Check(DocumentSaveRequest request)
    {
        if (!Enum.IsDefined(Issue) || !Enum.IsDefined(Backend) || RequiredConfirmations.IsDefault || RequiredConfirmations.Any(x => !Enum.IsDefined(x)))
            throw new InvalidDataException("Invalid save admission.");
        if (Issue != DocumentSaveIssue.None) return Issue;
        if (!ServerFileAvailable || request.Intent.Mode == DocumentSaveMode.ReplaceImage && !AtomicReplacementAvailable)
            return DocumentSaveIssue.CapabilityUnavailable;
        return RequiredConfirmations.All(request.Confirmations.Contains) ? DocumentSaveIssue.None : DocumentSaveIssue.ReviewRequired;
    }
}

/// <summary>Текущие права, сведения типа, лиц, страны, Similar и факса и проверки полной версии источника и назначения.</summary>
/// <remarks>Called before preparation and immediately before dispatch. DIV-121 requires explicit accepted
/// confirmations; preflight is not a substitute for source-compatible server CAS. Adapter has a finite deadline.</remarks>
public interface IDocumentSaveAdmission
{
    /// <summary>Читает точные текущие сведения запроса без промежуточного размещения, изменения схемы и отправки файла.</summary>
    Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token);
}

/// <summary>Подготавливает или повторно открывает зафиксированный источник в PDF/TIFF и удерживает его точный неизменный рабочий файл.</summary>
/// <remarks>Borrowed B12 source owner remains reserved for this request. Success returns opaque inspected metadata;
/// partial cleanup and bounded native worker ownership belong to the adapter. Never clears dirty state.</remarks>
public interface IDocumentSavePreparation
{
    /// <summary>Возвращает независимо проверенный результат точного зафиксированного графа или клиентского выбора.</summary>
    Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token);
    /// <summary>Освобождает только владение подготовкой этой операции при отсутствии отправки или подтверждённом завершении.</summary>
    Task ReleaseAsync(Guid operationId, CancellationToken token);
}

/// <summary>Закрытое заимствование архивного Temp; промежуточное размещение регистрирует владельца-операцию до создания физических файлов.</summary>
public sealed record DocumentSaveStage(Guid Token, int ArchiveId, DocumentSaveArtifact Artifact);

/// <summary>Физическое подтверждение только для чтения, что точный независимо принадлежащий промежуточный файл переживает завершение временной подготовки.</summary>
/// <remarks>The explicit stand staging adapter implements this for the shutdown handoff. Verification
/// must check sealed durable ownership/content and captured token without copying, dispatching or cleanup.
/// Caller owns the finite cancellable task. Implementing this grants no native save or DB authority.</remarks>
public interface IDocumentSaveStageVerifier
{
    /// <summary>Отклоняет отсутствующее, изменённое и несовпадающее подтверждение устойчивого промежуточного файла до освобождения временного источника.</summary>
    Task VerifyAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token);
}

/// <summary>Исключительное промежуточное размещение в архиве без произвольных путей в слое приложения и догадок при очистке.</summary>
/// <remarks>Root comes from the trusted archive catalog. Stage copies with bounded buffers, verifies bytes/hash,
/// closes streams before return and durably registers ownership. Unknown dispatch retains staged/prepared files.
/// Production/native and explicit test archive adapters remain separate; no timer is required.</remarks>
public interface IDocumentSaveStaging
{
    /// <summary>Возвращает защищённый принадлежащий операции промежуточный файл в запрошенном архиве, а не открытый поток и не подтверждение только по суффиксу.</summary>
    Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token);
    /// <summary>Удаляет только промежуточный файл этой операции после прерывания до отправки или подтверждённого обязательного завершения.</summary>
    Task ReleaseAsync(Guid operationId, CancellationToken token);
}

/// <summary>Небольшая запись восстановления без персональных данных; намеренно не позволяет повторить пользовательский запрос после перезапуска.</summary>
/// <remarks>Journal contains exact IDs, opaque tokens, scalar integrity facts and phase. It does not store property
/// values, persons, descriptions, source paths, raw provider errors or document content. DispatchIntent is a
/// one-way barrier: restart probes only, never resends. Revision protects conditional durable updates.</remarks>
public sealed record DocumentSaveJournalEntry(Guid OperationId, long Revision, int ActorId, DocumentSaveMode Mode,
    int ArchiveId, int? TargetDocumentId, int? TargetImageId, DocumentSavePhase Phase,
    DocumentSaveArtifact? Artifact, Guid? StageToken, DocumentSaveIdentities? Identities,
    DocumentSaveRequiredSteps Required, DocumentSaveRequiredSteps Completed)
{
    /// <summary>Неизменная закрытая связь получения; отсутствует у исторических операций и операций без получения.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? AcquisitionFingerprint { get; init; }
    /// <summary>Неизменные защищённые исходные данные получения, независимо проверенные настроенным владельцем инфраструктуры.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? AcquisitionRecoveryEnvelope { get; init; }
    /// <summary>Ограниченные исходные метаданные завершения, защищённые для текущего пользователя; не открытый запрос для повторного выполнения.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CompletionRecoveryEnvelope { get; init; }
    /// <summary>Устойчивая попытка обязательной группы реального сохранения; незакрытый барьер запрещает повтор при неопределённости.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? CompletionAttemptId { get; init; }
    /// <summary>Попытка завершилась известными подтверждёнными группами или доказанным отказом до записи.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CompletionAttemptClosed { get; init; }
    /// <summary>Обязанность освободить исходные ресурсы остаётся обнаружимой после предметного завершения и доказанного прерывания.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CleanupPending { get; init; }
    /// <summary>Известный отказ до отправки или с доказанным отсутствием последствий, сохранённый после перезапуска и очистки.</summary>
    /// <remarks>Absent on historical records; no reason is reconstructed for those entries. A safe closed
    /// code carries no provider text or private request data and grants no permission to redispatch.</remarks>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DocumentSaveIssue? AbortIssue { get; init; }
    /// <summary>Происхождение квитанции; сохраняется до подготовки и неизменно во всех фазах.</summary>
    public required DocumentSaveBackend Backend { get; init; }
    /// <summary>Намерение печатного, исходного или основного изображения служит безопасным скалярным подтверждением восстановления, а не выводится из сохранённого названия.</summary>
    public required DocumentSaveExpectedImage ExpectedImage { get; init; }
}

/// <summary>Устойчивое условное хранение фаз до отправки, при ответе и в начале восстановления.</summary>
public interface IDocumentSaveJournal
{
    /// <summary>Читает одну точную операцию; null разрешает первый допуск, но не повторное использование прерванного или завершённого идентификатора.</summary>
    Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token);
    /// <summary>Записывает полную запись и принудительно сохраняет её на носитель при совпадении предыдущей версии; null означает исключительное создание.</summary>
    /// <remarks>Return only after durable intent; failure forbids starting the server dispatch.</remarks>
    Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token);
    /// <summary>Возвращает ограниченный набор для восстановления при запуске, событии или запросе пользователя; незавершённые записи автоматически не выполняются.</summary>
    Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token);
}

/// <summary>Наблюдаемый однократный ответ; только явный ProvenNoEffects позволяет отклонить действие после отправки.</summary>
public sealed record DocumentSaveDispatchResult(DocumentSaveIdentities? Identities, bool ProvenNoEffects);
/// <summary>Точные текущие разрешённые серверные метаданные и независимо проверенный результат физического содержимого.</summary>
public sealed record DocumentSaveProbe(DocumentSaveIdentities Identities, int ArchiveId, DocumentSaveArtifact Artifact,
    bool ContentConfirmed, DocumentSaveRequiredSteps Completed, DocumentSaveBackend Backend,
    DocumentImageMetadata Image, int? MainImageId, DocumentPropertySnapshot Properties);

/// <summary>Исходная нетранзакционная граница архивного файла и восстановление точных идентификаторов.</summary>
/// <remarks>SQL adapter uses DataAccess INonTransactionalDatabaseExecutor once, without outer transaction/retry.
/// master/native implementation and atomic replacement must be proven before admission. Simulator is explicit.
/// All operations own finite dependency deadlines; cancellation/error after dispatch never proves no effects.</remarks>
public interface IDocumentSaveServer
{
    /// <summary>Отправляет ровно один раз после устойчивого сохранения намерения; итоговые идентификаторы всё ещё требуют разрешённой физической проверки.</summary>
    Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token);
    /// <summary>Проверяет только известные идентификаторы с точным подтверждением промежуточного содержимого; не ищет по названию, дате и похожему размеру.</summary>
    /// <remarks>Completed bits require exact confirmed completion evidence, never inference from the presence
    /// of arbitrary persons/links/fax rows. Restart without the private candidate requires a separately reviewed
    /// finalization action for unknown steps. Earlier confirmed bits cannot silently disappear from a valid probe.</remarks>
    Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token);
}

/// <summary>Обязательное завершение через исходные операции лиц, связей и факса, отдельное от серверной записи файла.</summary>
/// <remarks>Preserves each original SQL operation, its parameters, results and transaction/effect boundaries.
/// Agent DIV decisions cannot combine these operations into a new database transaction. A failure can leave
/// partial confirmed effects; the coordinator retains the journal and probes rather than claiming rollback or retrying.</remarks>
public interface IDocumentSaveFinalization
{
    /// <summary>Повторно проверяет текущие идентификаторы и права, вызывает исходные операции и возвращает только проверенные завершённые шаги.</summary>
    /// <remarks>No invented outer transaction, EForm delete or master/native file action. No implicit retries;
    /// callers must reconcile partial completion after failure or cancellation. Original-boundary implementations
    /// throw DocumentSaveFinalizationException with earlier confirmed groups so the coordinator can journal them
    /// even after cancellation. Normal completion also preserves late-cancellation observations.</remarks>
    Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token);
}

/// <summary>Необязательные действия рабочего списка, сообщения, окна и электронной формы после подтверждённого обязательного завершения.</summary>
public interface IDocumentSaveFollowUps
{
    /// <summary>Однократно выполняет зафиксированные необязательные действия после проверки полного завершения и происхождения; безопасные ошибки не вызывают повторную отправку содержимого.</summary>
    /// <remarks>The completion contains actual IDs, exact required mask and backend. Native implementations must
    /// reject SimulatorArchive before any settings/Work/message effect; recovery never invokes this method.</remarks>
    Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token);
}

/// <summary>Закрытый набор ошибок сохранения слоя приложения без путей, свойств, сообщений драйвера и содержимого документа.</summary>
/// <remarks>Used by preparation/admission adapters when the coordinator can report a precise safe issue.
/// This does not reinterpret an original SQL error, prove rollback or authorize retry after dispatch.</remarks>
public sealed class DocumentSaveOperationException : Exception
{
    /// <summary>Безопасная категория ошибки; не описывает успешное сохранение.</summary>
    public DocumentSaveIssue Issue { get; }

    /// <summary>Создаёт безопасную ошибку приложения для недоступной, занятой или неверной операции сохранения.</summary>
    public DocumentSaveOperationException(DocumentSaveIssue issue) : base("Document save operation did not complete.")
    {
        if (!Enum.IsDefined(issue) || issue == DocumentSaveIssue.None) throw new ArgumentOutOfRangeException(nameof(issue));
        Issue = issue;
    }
}

/// <summary>Неуспешная исходная серверная операция, всё же вернувшая фактические положительные идентификаторы результата.</summary>
/// <remarks>Legacy DocImageInsert observes output IDs even when execution reports failure. A future native
/// adapter must preserve those observations without turning the original failure into successful dispatch.
/// The coordinator journals them and returns uncertainty; only separate authorized recovery may probe them.
/// No raw SQL error, parameter values, user content or inferred identity is carried here.</remarks>
public sealed class DocumentSaveDispatchException : Exception
{
    /// <summary>Фактически наблюдаемые идентификаторы результата, а не значения, угаданные по свойствам и именам промежуточных файлов.</summary>
    public DocumentSaveIdentities Identities { get; }

    /// <summary>Сохраняет положительные идентификаторы неуспешного исходного RPC, явно сохраняя результат ошибки.</summary>
    public DocumentSaveDispatchException(DocumentSaveIdentities identities) : base("Original document save operation failed with observed identities.")
    {
        ArgumentNullException.ThrowIfNull(identities); identities.Validate(); Identities = identities;
    }
}
