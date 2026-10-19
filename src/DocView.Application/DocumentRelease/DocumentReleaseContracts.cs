namespace DocView.Application;

/// <summary>Безопасная классификация ошибок поставщика или владельца для наблюдений выдачи и допуска аудита.</summary>
/// <remarks>No input, SQL, driver message or permission capability is carried by this classification.</remarks>
public enum DocumentReleaseIssue
{
    /// <summary>Простая операция успешно завершилась.</summary>
    None,
    /// <summary>Зафиксированный ввод неверен или превышает существующий предел поля.</summary>
    InvalidInput,
    /// <summary>Скалярный ответ имеет неверное число элементов, тип или значение.</summary>
    ProtocolFailure,
    /// <summary>Истёк конечный срок наблюдения или обращения к зависимости.</summary>
    TimedOut,
    /// <summary>Необходимая зависимость недоступна.</summary>
    Unavailable,
    /// <summary>Подтверждённый пользователь не может выполнить операцию зависимости.</summary>
    AccessDenied,
    /// <summary>Ошибка зависимости без более точной безопасной классификации.</summary>
    ExecutionFailure,
    /// <summary>Замечена отмена; статус аудита отдельно описывает определённость последствий.</summary>
    Cancelled
}

/// <summary>Одна независимая некэшируемая маска прав отправки, возвращённая исходной функцией архивного или несохранённого документа.</summary>
/// <remarks>Used by future release composition. An observation does not authorize a later output or another source.</remarks>
public sealed class DocumentReleaseRightsObservation
{
    private DocumentReleaseRightsObservation(int mask) => RawMask = mask;
    /// <summary>Исходная проверенная маска Email=1, Download=2, Print=4, включая запрещающую нулевую маску.</summary>
    public int RawMask { get; }
    /// <summary>Только бит Email разрешает электронную почту; Download и Print его не заменяют.</summary>
    public bool CanEmail => (RawMask & 1) != 0;
    /// <summary>Только независимый бит Download разрешает выгрузку.</summary>
    public bool CanDownload => (RawMask & 2) != 0;
    /// <summary>Только бит Print разрешает печать.</summary>
    public bool CanPrint => (RawMask & 4) != 0;
    /// <summary>Создаёт наблюдение поставщика, не принимая неизвестные биты и выдуманное разрешение по умолчанию.</summary>
    public static DocumentReleaseRightsObservation FromMask(int mask) => mask is >= 0 and <= 7
        ? new(mask) : throw new ArgumentOutOfRangeException(nameof(mask), "Invalid send-rights mask.");
    /// <summary>Подавляет случайную сериализацию наблюдений, связанных с источником.</summary>
    public override string ToString() => nameof(DocumentReleaseRightsObservation);
}

/// <summary>Исходная зафиксированная причина и отдельно проверенное SQL-представление для архивного аудита.</summary>
/// <remarks>Created by the trusted reason projector. Values are private user content and must never enter logging.
/// This object establishes validated shape, not SQL execution proof or permission.</remarks>
public sealed class DocumentReleaseProjectedReason
{
    private DocumentReleaseProjectedReason(string rawValue, string auditValue)
    { RawValue = rawValue; AuditValue = auditValue; }
    /// <summary>Неизменный зафиксированный ввод, хранящийся отдельно от SQL-параметра с удалёнными краевыми пробелами.</summary>
    public string RawValue { get; }
    /// <summary>Фактическое SQL-представление; его пробелы не меняются незаметно после чтения.</summary>
    public string AuditValue { get; }
    /// <summary>Создаёт проверенное представление без удаления пробелов и обрезки обоих сохранённых значений.</summary>
    public static DocumentReleaseProjectedReason FromProjection(string rawValue, string auditValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue) || rawValue.Trim().Length < 2 ||
            string.IsNullOrWhiteSpace(auditValue) || auditValue.Length > DocumentReleaseAuditRequest.MaximumReasonLength)
            throw new ArgumentException("Invalid release reason projection.");
        return new(rawValue, auditValue);
    }
    /// <summary>Не допускает исходную и преобразованную причину в случайную диагностику.</summary>
    public override string ToString() => nameof(DocumentReleaseProjectedReason);
}

/// <summary>Взаимоисключающие результат простой операции или преобразования и безопасно классифицированная ошибка.</summary>
/// <remarks>Failed reads carry no fallback row. Caller cancellation is normally propagated by the observation owner.</remarks>
public sealed class DocumentReleaseReadResult<T> where T : class
{
    private DocumentReleaseReadResult(T? value, DocumentReleaseIssue issue) { Value = value; Issue = issue; }
    /// <summary>Только фактическое завершённое значение; при ошибке частичные наблюдения не выдаются.</summary>
    public T? Value { get; }
    /// <summary>Безопасная классификация; None сопровождает только непустое завершённое значение.</summary>
    public DocumentReleaseIssue Issue { get; }
    /// <summary>Признак получения завершённого значения простой операцией; не подразумевает разрешения выдачи.</summary>
    public bool Succeeded => Value is not null;
    /// <summary>Создаёт завершённое значение поставщика; null не может означать успешное наблюдение.</summary>
    public static DocumentReleaseReadResult<T> Completed(T value)
    { ArgumentNullException.ThrowIfNull(value); return new(value, DocumentReleaseIssue.None); }
    /// <summary>Создаёт ошибку без значения и чувствительных диагностических данных.</summary>
    public static DocumentReleaseReadResult<T> Failed(DocumentReleaseIssue issue)
    {
        if (!Enum.IsDefined(issue) || issue == DocumentReleaseIssue.None)
            throw new ArgumentException("Invalid release failure classification.", nameof(issue));
        return new(null, issue);
    }
    /// <summary>Подавляет сериализацию потенциально чувствительного значения.</summary>
    public override string ToString() => nameof(DocumentReleaseReadResult<T>);
}

/// <summary>Точные неизменные входные данные единственного архивного аудита, отдельные от исходной причины и запросов файлового вывода.</summary>
/// <remarks>The trusted composition supplies the captured destination directory, not a logical filename.
/// Validation performs no path I/O or permission check; employee/time remain server-owned.</remarks>
public sealed record DocumentReleaseAuditRequest(int DocumentId, int ImageId, string MachineName,
    string DestinationDirectory, DocumentReleaseProjectedReason Reason)
{
    /// <summary>Исходный предел поля компьютера; SQL сохраняет прежний Unicode-параметр и серверное преобразование varchar.</summary>
    public const int MaximumMachineLength = 50;
    /// <summary>Исходный предел поля каталога аудита; не является ограничением имени файла Windows.</summary>
    public const int MaximumDirectoryLength = 500;
    /// <summary>Исходный предел nvarchar преобразованной причины, измеряемый в кодовых единицах UTF16.</summary>
    public const int MaximumReasonLength = 300;
    /// <summary>Проверяет предпосылки отправки, не меняя зафиксированные строки и не обращаясь к источнику или передаче.</summary>
    public bool IsValid => DocumentId > 0 && ImageId > 0 &&
        !string.IsNullOrWhiteSpace(MachineName) && MachineName.Length <= MaximumMachineLength &&
        !string.IsNullOrWhiteSpace(DestinationDirectory) && DestinationDirectory.Length <= MaximumDirectoryLength &&
        Reason is not null && !string.IsNullOrWhiteSpace(Reason.AuditValue) && Reason.AuditValue.Length <= MaximumReasonLength;
    /// <summary>Не допускает идентификаторы, компьютер, путь и пользовательскую причину в случайный журнал.</summary>
    public override string ToString() => nameof(DocumentReleaseAuditRequest);
}

/// <summary>Определённость одной попытки архивного аудита; принятый аудит не является квитанцией публикации файла.</summary>
public enum DocumentReleaseAuditStatus
{
    /// <summary>Единственная запись вернула один проверенный положительный идентификатор.</summary>
    Admitted,
    /// <summary>Проверка или ошибка зависимости подтверждает отсутствие отправки и последствий.</summary>
    Failed,
    /// <summary>Команда могла зафиксироваться; автоматическое повторение и компенсация запрещены.</summary>
    Unknown
}

/// <summary>Точный положительный результат допуска аудита либо ошибка с отдельно сохранённой неопределённостью последствий.</summary>
/// <remarks>Used by future archive mark preparation, which must additionally prove exact marked bytes/source.
/// Unknown has no invented identity and must not be retried automatically. No cleanup API is provided.</remarks>
public sealed class DocumentReleaseAuditResult
{
    private DocumentReleaseAuditResult(DocumentReleaseAuditStatus status, int? identity, DocumentReleaseIssue issue)
    { Status = status; AdmissionId = identity; Issue = issue; }
    /// <summary>Определённость последствий, независимая от классификации истечения срока и отмены.</summary>
    public DocumentReleaseAuditStatus Status { get; }
    /// <summary>Фактический положительный идентификатор только после подтверждённого допуска.</summary>
    public int? AdmissionId { get; }
    /// <summary>Безопасная диагностика; None только для подтверждённой принятой записи.</summary>
    public DocumentReleaseIssue Issue { get; }
    /// <summary>Создаёт квитанцию проверенного фактического положительного идентификатора, возвращённого доверенным исполнителем записи.</summary>
    public static DocumentReleaseAuditResult Admitted(int identity) => identity > 0
        ? new(DocumentReleaseAuditStatus.Admitted, identity, DocumentReleaseIssue.None)
        : throw new ArgumentOutOfRangeException(nameof(identity), "Invalid audit identity.");
    /// <summary>Записывает известную ошибку без идентификатора и без подразумеваемого вывода.</summary>
    public static DocumentReleaseAuditResult Failed(DocumentReleaseIssue issue) => Failure(DocumentReleaseAuditStatus.Failed, issue);
    /// <summary>Записывает возможность фиксации действия без вывода об откате и без выдуманного идентификатора.</summary>
    public static DocumentReleaseAuditResult Unknown(DocumentReleaseIssue issue) => Failure(DocumentReleaseAuditStatus.Unknown, issue);
    private static DocumentReleaseAuditResult Failure(DocumentReleaseAuditStatus status, DocumentReleaseIssue issue)
    {
        if (!Enum.IsDefined(issue) || issue == DocumentReleaseIssue.None)
            throw new ArgumentException("Invalid audit failure classification.", nameof(issue));
        return new(status, null, issue);
    }
    /// <summary>Подавляет случайную сериализацию идентификатора аудита.</summary>
    public override string ToString() => nameof(DocumentReleaseAuditResult);
}
