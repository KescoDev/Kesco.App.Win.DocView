using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Происхождение квитанции; имитируемый архив не разрешает устанавливать контрольную точку реального источника БД.</summary>
public enum DocumentSaveBackend
{
    /// <summary>Проверенный исходный контракт архива и поставщика, совместимый с рабочей средой.</summary>
    NativeArchive,
    /// <summary>Явный отдельный тестовый архив без равнозначности рабочей БД и файловой системе.</summary>
    SimulatorArchive
}

/// <summary>Явное действие архивного файла, выбранное при проверке; замена не превращается в неявную новую версию.</summary>
/// <remarks>Move and electronic-form mutation have different source protocols and are not file-save modes.</remarks>
public enum DocumentSaveMode
{
    /// <summary>Создать документ с первым проверенным представлением PDF/TIFF.</summary>
    NewDocument,
    /// <summary>Добавить представление существующему разрешённому документу.</summary>
    NewImage,
    /// <summary>Условно заменить точное существующее представление; требуется доказанная серверная атомарная проверка с заменой.</summary>
    ReplaceImage,
    /// <summary>Добавить изображение, связанное с выбранной текущей печатной формой.</summary>
    PrintedForm,
    /// <summary>Скопировать разрешённый источник в явно выбранный целевой документ.</summary>
    CopyImage
}

/// <summary>Отделённые архивная цель и выбор свойств и лиц; названия и пути не являются идентификаторами.</summary>
/// <remarks>Used by B13 review/orchestration. Provider normalization and permission remain server-owned.
/// All confirmations belong to this immutable candidate, not a later edited dialog.</remarks>
public sealed record DocumentSaveIntent(DocumentSaveMode Mode, int ArchiveId, int? DocumentId, int? ImageId,
    int? PrintedFormId, bool MakeMain, int? OriginalStorageId, DocumentPropertyDraft Properties)
{
    /// <summary>Отклоняет невозможные сочетания цели до допуска артефакта и изменения сервера.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Properties);
        if (!Enum.IsDefined(Mode) || ArchiveId <= 0 || DocumentId is <= 0 || ImageId is <= 0 ||
            PrintedFormId is <= 0 || OriginalStorageId is <= 0 || Properties.Values is null ||
            Properties.Values.TypeId <= 0 || Properties.Values.Name is null || Properties.Values.Name.Length > 100 ||
            Properties.Values.Number is null || Properties.Values.Number.Length > 50 ||
            Properties.Values.Description is null || Properties.Values.Description.Length > 500 ||
            Properties.Values.Date is { Year: < 1753 } ||
            Properties.EditablePersonIds.IsDefault || Mode != DocumentSaveMode.ReplaceImage && Properties.EditablePersonIds.IsEmpty ||
            Properties.EditablePersonIds.Length > 1024 ||
            Properties.EditablePersonIds.Any(id => id <= 0) ||
            Properties.EditablePersonIds.Distinct().Count() != Properties.EditablePersonIds.Length ||
            (Mode == DocumentSaveMode.NewDocument ? DocumentId is not null : DocumentId is null) ||
            (Mode == DocumentSaveMode.ReplaceImage ? ImageId is null : ImageId is not null) ||
            (Mode == DocumentSaveMode.PrintedForm ? PrintedFormId is null : PrintedFormId is not null))
            throw new ArgumentException("Invalid archive save target.");
    }
}

/// <summary>Проверенное подтверждение закрытого рабочего файла; непрозрачный токен не является разрешением и квитанцией сохранённого документа.</summary>
/// <remarks>Technical adapter owns resolution/lifetime. SHA256 is private integrity evidence and must never be logged.
/// Only TIF/PDF output may cross this boundary; other local formats are converted during preparation.</remarks>
public sealed record DocumentSaveArtifact(Guid Token, EditingOutputFormat Format, int Pages, long Bytes, string Sha256)
{
    /// <summary>Исключает закрытый отпечаток документа из случайной подстановки записи в строку.</summary>
    public override string ToString() => nameof(DocumentSaveArtifact);
    /// <summary>Проверяет конечные скалярные сведения без открытия, доверия суффиксу и загрузки файла в буфер.</summary>
    public void Validate()
    {
        if (Token == Guid.Empty || !Enum.IsDefined(Format) || Pages <= 0 || Pages > DocumentEditingState.MaximumPages ||
            Bytes is <= 0 or > 1024L * 1024 * 1024 || Sha256 is null || Sha256.Length != 64 || Sha256.Any(c => !char.IsAsciiHexDigit(c)))
            throw new ArgumentException("Invalid inspected save artifact.");
    }
}

/// <summary>Явно зафиксированные страницы источника и вывод; пустой массив означает все включённые страницы зафиксированной версии источника.</summary>
/// <remarks>Editing IDs and client zero-based indices are different identity spaces. A fragment is native coordinates
/// for exactly one captured page; the preparation adapter checks that page's geometry before any output.</remarks>
public sealed record DocumentSaveSelection(EditingOutputFormat Format, ImmutableArray<Guid> EditingPages,
    ImmutableArray<int> ClientPageIndices, EditingOutputOptions? Options = null, EditingRectangle? Fragment = null)
{
    /// <summary>Запрашивает независимо принадлежащий остаток включённых страниц для исходного продолжения SavePart.</summary>
    /// <remarks>Only an explicit editing-page subset supports this choice. It grants no replacement,
    /// checkpoint or source cleanup authority; the Application owner retains the output separately.</remarks>
    public bool RetainPageRemainder { get; init; }

    /// <summary>Отклоняет неверный, неоднозначный и чрезмерный выбор без угадывания номеров страниц и единиц обрезки.</summary>
    public void Validate()
    {
        if (!Enum.IsDefined(Format) || EditingPages.IsDefault || ClientPageIndices.IsDefault ||
            EditingPages.Length > DocumentEditingState.MaximumPages || ClientPageIndices.Length > DocumentEditingState.MaximumPages ||
            !EditingPages.IsEmpty && !ClientPageIndices.IsEmpty ||
            RetainPageRemainder && (EditingPages.IsEmpty || !ClientPageIndices.IsEmpty || Fragment is not null) ||
            EditingPages.Any(id => id == Guid.Empty) ||
            EditingPages.Distinct().Count() != EditingPages.Length || ClientPageIndices.Any(index => index < 0) ||
            ClientPageIndices.Distinct().Count() != ClientPageIndices.Length ||
            Options?.Format is { } chosen && chosen != Format ||
            Fragment is { } crop && (!crop.IsFinite || crop.X < 0 || crop.Y < 0 || crop.Width <= 0 || crop.Height <= 0 ||
                EditingPages.Length + ClientPageIndices.Length != 1))
            throw new ArgumentException("Invalid captured save output.");
        Options?.Validate();
    }
}

/// <summary>Несекретные обязательные сведения изображения для точного восстановления после удаления черновика с персональными данными.</summary>
/// <remarks>MakeMain=false is not a request to remove an existing main pointer. Original server selects the first
/// image when no main exists; a new document must therefore have its returned first image as main.</remarks>
public sealed record DocumentSaveExpectedImage(int? PrintedFormId, int OriginalStorageId, bool MustBeMain)
{
    /// <summary>Проверяет скалярные идентификаторы ссылок, не принимая отрицательное хранилище и нулевые подстановки печатной формы.</summary>
    public void Validate()
    {
        if (PrintedFormId is <= 0 || OriginalStorageId < 0) throw new ArgumentException("Invalid expected image facts.");
    }
}

/// <summary>Фактические серверные идентификаторы из ответа или явной сверки точных идентификаторов.</summary>
public sealed record DocumentSaveIdentities(int DocumentId, int ImageId)
{
    /// <summary>Не принимает нулевые подстановки, догадки и отрицательные идентификаторы как достоверные сохранённые объекты.</summary>
    public void Validate()
    {
        if (DocumentId <= 0 || ImageId <= 0) throw new ArgumentException("Invalid saved identities.");
    }
}

/// <summary>Обязательное завершение только в БД, отдельное от нетранзакционной отправки серверного файла.</summary>
[Flags]
public enum DocumentSaveRequiredSteps
{
    /// <summary>Дополнительные шаги не запрошены.</summary>
    None = 0,
    /// <summary>Достоверные проверенные метаданные и редактируемые роли лиц.</summary>
    PropertiesAndPersons = 1,
    /// <summary>Явные проверенные связи, относящиеся к сохранению.</summary>
    Links = 2,
    /// <summary>Условное связывание с зафиксированным входящим или исходящим факсом.</summary>
    FaxAssociation = 4
}

/// <summary>Устойчивое подтверждение фазы; поздние фазы не подразумевают атомарность между БД и файловой системой.</summary>
public enum DocumentSavePhase
{
    /// <summary>Управляемая операция существует; отправка не допущена.</summary>
    Accepted,
    /// <summary>Независимая подготовка или повторное открытие успешны.</summary>
    Prepared,
    /// <summary>Зарегистрирован закрытый архивный Temp-файл с проверенным хешем.</summary>
    Staged,
    /// <summary>Устойчивое намерение предшествует единственной отправке серверу; сбой с этой точки запрещает автоматическую повторную отправку.</summary>
    DispatchIntent,
    /// <summary>Фактически возвращённые идентификаторы устойчиво сохранены; содержимое ещё не проверено.</summary>
    ServerReturned,
    /// <summary>Точные разрешённые метаданные совпадают с независимо проверенным физическим содержимым.</summary>
    ContentConfirmed,
    /// <summary>Обязательные шаги только в БД имеют фактическую условную квитанцию.</summary>
    Finalized,
    /// <summary>Подтверждённое обязательное завершение записано до очистки собственного промежуточного хранения.</summary>
    Completed,
    /// <summary>Отмена или отказ до отправки завершены; для этого идентификатора операции отправка запрещена.</summary>
    Aborted
}

/// <summary>Достоверный пользовательский результат попытки сохранения файла; неопределённость сохраняет владение восстановлением.</summary>
public enum DocumentSaveOutcome
{
    /// <summary>Нет допуска, отмена до отправки либо очередь занята; серверных последствий нет.</summary>
    NotStarted,
    /// <summary>Проверка, возможность или текущие полномочия отклонили действие до отправки.</summary>
    Rejected,
    /// <summary>Содержимое подтверждено; до объявления успеха всего действия нужно проверить обязательное завершение.</summary>
    Committed,
    /// <summary>Отправка могла иметь последствия, но точное содержимое или обязательное завершение не подтверждены.</summary>
    OutcomeUnknown
}

/// <summary>Замкнутые коды причин для безопасного интерфейса и журнала; исходные исключения поставщика и закрытые значения не становятся диагностикой.</summary>
public enum DocumentSaveIssue
{
    /// <summary>Недоступная зависимость и конфликт не обнаружены.</summary>
    None,
    /// <summary>Явные обязательные подтверждения или текущие сведения свойств требуют проверки.</summary>
    ReviewRequired,
    /// <summary>Отказано в текущем разрешении исполнителя, источника чтения или цели.</summary>
    Denied,
    /// <summary>Зафиксированное исходное состояние источника или назначения изменилось.</summary>
    Conflict,
    /// <summary>Контракт серверной записи файла или обязательной атомарной замены недоступен.</summary>
    CapabilityUnavailable,
    /// <summary>Ограниченная ёмкость операций исчерпана.</summary>
    Busy,
    /// <summary>Вызывающая сторона отменила действие до наблюдаемого завершения.</summary>
    Cancelled,
    /// <summary>Срок операции истёк.</summary>
    TimedOut,
    /// <summary>Проверенный результат и физическая или серверная квитанция не совпадают.</summary>
    InvalidReceipt,
    /// <summary>Закрытый журнал восстановления не смог устойчиво записать фазу.</summary>
    JournalUnavailable,
    /// <summary>У одной или нескольких исходных обязательных операций метаданных, лиц, связей или факса нет подтверждённой квитанции.</summary>
    FinalizationIncomplete,
    /// <summary>Только явная сверка оператором позволяет определить результат потерянного ответа.</summary>
    ReconciliationRequired,
    /// <summary>Ошибка зависимости; закрытые подробности не раскрываются.</summary>
    DependencyFailed,
    /// <summary>Точные исходные ввод или результат запроса не помещаются в документированную клиентскую и серверную границу чтения.</summary>
    CriteriaCapacityExceeded
}

/// <summary>Достоверный результат сохранения для представления и проверки контрольной точки редактора.</summary>
/// <remarks>Only CanCheckpointNativeSource permits resetting a native draft or releasing its acquisition source.
/// IsComplete can also describe a standalone simulator result. Optional workflow failures remain
/// separate and never authorize resending content. Artifact creation or a returned row ID alone cannot complete it.</remarks>
public sealed record DocumentSaveResult(Guid OperationId, DocumentSaveOutcome Outcome, DocumentSavePhase Phase,
    DocumentSaveIdentities? Identities, DocumentSaveRequiredSteps Required, DocumentSaveRequiredSteps Completed,
    DocumentSaveIssue Issue, ImmutableArray<DocumentSaveIssue> FollowUpIssues)
{
    /// <summary>Подтверждённый предметный результат не доказывает освобождение; true удерживает исходного владельца для явной очистки и восстановления.</summary>
    public bool CleanupRequired { get; init; }
    /// <summary>Явное происхождение, закреплённое при допуске и сохранённое в восстановлении.</summary>
    public DocumentSaveBackend Backend { get; init; }
    /// <summary>Все обязательные шаги и физическое содержимое подтверждены; ошибки необязательного продолжения этого не отменяют.</summary>
    public bool IsComplete => Outcome == DocumentSaveOutcome.Committed && Phase == DocumentSavePhase.Completed &&
        Identities is { DocumentId: > 0, ImageId: > 0 } && (Completed & Required) == Required;
    /// <summary>Успех имитатора не очищает реальный черновик SQL и архива и не освобождает его источник получения.</summary>
    public bool CanCheckpointNativeSource => IsComplete && Backend == DocumentSaveBackend.NativeArchive;
}
