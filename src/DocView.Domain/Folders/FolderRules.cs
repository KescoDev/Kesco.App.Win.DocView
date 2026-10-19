namespace DocView.Domain;

/// <summary>Направление сообщения относительно сотрудника-владельца целевой рабочей папки.</summary>
public enum FolderRuleMode : byte
{
    /// <summary>Владелец папки отправил сообщение документа.</summary>
    Sent = 1,
    /// <summary>Владелец папки получил сообщение документа.</summary>
    Received = 2
}

/// <summary>Независимые прежние варианты расширения типа документа; точное совпадение всегда включено.</summary>
[Flags]
public enum FolderRuleTypeExpansion : byte
{
    /// <summary>Только выбранный тип.</summary>
    Exact = 0,
    /// <summary>Также строгие потомки выбранного типа.</summary>
    Descendants = 1,
    /// <summary>Также соседние типы под безымянным родителем синонимов.</summary>
    Synonyms = 2
}

/// <summary>Сохранённые условия сортировки; отсутствие обозначается null, а не скрытым признаком включения.</summary>
/// <remarks>Used by the folder rule editor and manual/automatic matchers. Name is trimmed on save;
/// message text is preserved verbatim. Opposite participant fields of existing records are retained until
/// the editor explicitly changes direction. The unavailable NotMessageText option has no persistence contract.</remarks>
public sealed record FolderRuleDefinition(string Name, FolderRuleMode Mode = FolderRuleMode.Received,
    int? SenderId = null, int? RecipientId = null, int? SignerId = null, int? TypeId = null,
    FolderRuleTypeExpansion TypeExpansion = FolderRuleTypeExpansion.Descendants | FolderRuleTypeExpansion.Synonyms,
    int? PersonId = null, int? RelatedDocumentId = null, string? MessageText = null,
    int? NotSignerId = null, int? NotPersonId = null, int? UnrelatedDocumentId = null)
{
    /// <summary>Проверяет ограниченный текст, положительные идентификаторы и поддерживаемые признаки до вызова поставщика.</summary>
    /// <remarks>Provider separately verifies reference visibility and lossless encoding in its original storage.</remarks>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > 300 || Name.Contains('\0'))
            throw new ArgumentException("Укажите название правила длиной до 300 символов.");
        if (!Enum.IsDefined(Mode) || ((byte)TypeExpansion & ~3) != 0)
            throw new ArgumentException("Неизвестный режим правила или поиска типов.");
        if (new[] { SenderId, RecipientId, SignerId, TypeId, PersonId, RelatedDocumentId,
            NotSignerId, NotPersonId, UnrelatedDocumentId }.Any(x => x is <= 0))
            throw new ArgumentException("Идентификаторы условий должны быть положительными.");
        if (MessageText is { } text && (text.Length is 0 or > 300 || text.Contains('\0')))
            throw new ArgumentException("Текст условия должен содержать от 1 до 300 символов.");
        if (new[] { SenderId, RecipientId, SignerId, TypeId, PersonId, RelatedDocumentId,
            NotSignerId, NotPersonId, UnrelatedDocumentId }.All(x => x is null) && MessageText is null)
            throw new ArgumentException("Добавьте хотя бы одно условие правила.");
    }
}

/// <summary>Полная отделённая версия правила; аудит и все условия участвуют в проверке одновременных изменений.</summary>
public sealed record FolderRuleSnapshot(int Id, WorkFolderKey Destination, FolderRuleDefinition Definition,
    int ModifiedBy, DateTime ModifiedUtc);

/// <summary>Одна упорядоченная ограниченная страница правил разрешённого некорневого назначения.</summary>
public sealed record FolderRulePage(IReadOnlyList<FolderRuleSnapshot> Items, bool HasMore);

/// <summary>Зафиксированная область ручного применения; корень обозначается null, владелец должен совпадать с назначением правила.</summary>
/// <remarks>Preview is advisory. Native execution preserves its original server scope after a non-atomic preflight.</remarks>
public sealed record FolderRuleApplyRequest(FolderRuleSnapshot Rule, WorkFolderKey Source, bool IncludeSubfolders)
{
    /// <summary>Отклоняет неверные идентификаторы и область другого владельца без доверия загруженным правам интерфейса.</summary>
    public void Validate()
    {
        if (Rule.Id <= 0 || Rule.Destination.FolderId is null || Source.EmployeeId != Rule.Destination.EmployeeId)
            throw new ArgumentException("Правило и исходная папка должны принадлежать одному рабочему пространству.");
        Rule.Definition.Validate();
    }
}

/// <summary>Явные результаты безопасного восстановления редактора; отказ и отсутствие не дают разрешения.</summary>
public enum FolderRuleOutcome
{
    /// <summary>Запись или чтение завершены с подтверждённой квитанцией.</summary>
    Completed,
    /// <summary>Неизменённому редактору не требуются запись и обновление аудита.</summary>
    Unchanged,
    /// <summary>Зафиксированные папка или правило больше недоступны пользователю.</summary>
    Unavailable,
    /// <summary>Кто-то изменил зафиксированную версию правила.</summary>
    Stale,
    /// <summary>Другое правило назначения уже имеет это имя.</summary>
    DuplicateName,
    /// <summary>Другое правило назначения уже имеет эти условия.</summary>
    DuplicateConditions,
    /// <summary>Текст нельзя сохранить без потерь в исходной кодировке столбца.</summary>
    InvalidEncoding,
    /// <summary>Выбранный идентификатор условия отсутствует или не разрешён.</summary>
    InvalidReference,
    /// <summary>Действие превышает объявленный предел совпадений или истории.</summary>
    CapacityExceeded,
    /// <summary>Операция вернулась нормально без точных причинно связанных переходов; требуется обновление, записи отмены не выдумываются.</summary>
    AppliedWithoutTransitionReceipt
}

/// <summary>Подтверждённое состояние правила после триггеров либо конфликт без изменения.</summary>
public sealed record FolderRuleWriteResult(FolderRuleOutcome Outcome, FolderRuleSnapshot? Rule = null);

/// <summary>Полная проверенная последовательность удалений; частичные и неизвестные исходные последствия выдаются типизированной ошибкой.</summary>
public sealed record FolderRuleDeleteResult(FolderRuleOutcome Outcome, int Deleted = 0);

/// <summary>Чтение количества совпадений и ограниченной выборки идентификаторов; не удерживает содержимое документов и визуальные объекты.</summary>
public sealed record FolderRulePreview(FolderRuleOutcome Outcome, int Matched = 0, int WouldAdd = 0,
    int WouldRemoveRoot = 0, IReadOnlyList<int>? Sample = null)
{
    /// <summary>Базовая операция использует прежнюю область разрешённого представления; корень и поддерево могут включать другие видимые рабочие области.</summary>
    public bool UsesAuthorizedViewScope { get; init; }
}

/// <summary>Точные переходы только от владеющей операции; подтверждение без квитанции не входит в историю отмены.</summary>
public sealed record FolderRuleApplyResult(FolderRuleOutcome Outcome, int Matched = 0, WorkBatchReceipt? Receipt = null);
