using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Неизменные полномочия карточки для операции связи; смена активной карточки не меняет уже выполняемое действие.</summary>
public sealed record DocumentLinkScope(DocumentReadContext Origin, int DocumentId);

/// <summary>Один явный выбор и направление; связи полей всегда относятся к результирующему дочернему документу.</summary>
public sealed record DocumentLinkProposal(DocumentLinkScope Root, DocumentLinkScope Target, CatalogLinkDirection Direction, int? FieldId = null)
{
    /// <summary>Конечная точка основания из зафиксированного направления, а не отображаемого названия.</summary>
    public int ParentId => Direction == CatalogLinkDirection.Bases ? Target.DocumentId : Root.DocumentId;
    /// <summary>Производная конечная точка, чья форма владеет выбранным полем.</summary>
    public int ChildId => Direction == CatalogLinkDirection.Bases ? Root.DocumentId : Target.DocumentId;
}

/// <summary>Безопасный результат проверки циклов и дубликатов без скрытых идентификаторов путей и метаданных документов.</summary>
public enum DocumentLinkCheck
{
    /// <summary>Препятствие графа не обнаружено; допустимое число связей всё ещё определяет исходная серверная процедура при записи.</summary>
    Available,
    /// <summary>Прямая связь уже существует по исходному правилу дубликатов с учётом поля.</summary>
    Duplicate,
    /// <summary>Прямая связь противоположного направления уже существует.</summary>
    Reverse,
    /// <summary>Обратный путь создал бы цикл.</summary>
    Cycle,
    /// <summary>Зафиксированные полномочия конечной точки недоступны либо разрешают только чтение.</summary>
    Denied,
    /// <summary>Ограниченный граф не удалось проверить полностью; это не разрешение вставки.</summary>
    TooComplex,
    /// <summary>Документ не может быть связан с самим собой.</summary>
    Self,
    /// <summary>Исходный выбор роли общей связи запрещает более позднее основание для более раннего производного документа.</summary>
    DateOrder
}

/// <summary>Полная сохранённая версия связи, включая оба исходных поля порядка и серверный аудит.</summary>
public sealed record DocumentLinkRelation(int Id, int ParentId, int ChildId, int? FieldId,
    int ParentOrder, int ChildOrder, int ModifiedBy, DateTime ModifiedAt);

/// <summary>Отделённая проверка создания; полные версии конечных точек аннулируют ранее подтверждённый выбор.</summary>
public sealed record DocumentLinkReview(DocumentLinkProposal Proposal, DocumentPropertySnapshot Root,
    DocumentPropertySnapshot Target, DocumentLinkCheck Check);

/// <summary>Одна разрешённая точная связь и исходные состояния конечных точек для удаления и упорядочения.</summary>
public sealed record DocumentLinkSnapshot(DocumentLinkScope Scope, DocumentLinkRelation Relation,
    DocumentPropertySnapshot Root, DocumentPropertySnapshot Target)
{
    /// <summary>Зафиксированная группа поля или типа всплывающего списка; null означает несгруппированный раздел общих связей.</summary>
    public DocumentLinkNodeKey? Group { get; init; }
    /// <summary>Направление относительно зафиксированной карточки, а не дерева, выбранного позднее.</summary>
    public CatalogLinkDirection Direction => Relation.ChildId == Scope.DocumentId ? CatalogLinkDirection.Bases : CatalogLinkDirection.Results;
    /// <summary>Полномочия прямого связанного документа для повторных проверок; не дают разрешение через скрытый корень.</summary>
    public DocumentLinkScope TargetScope => new(new DocumentNodeContext(Scope.DocumentId, Direction), Target.DocumentId);
}

/// <summary>Фактический результат изменения связи; квитанции после триггеров отличают отсутствие изменений, конфликт и отказ от фиксации.</summary>
public enum DocumentLinkOutcome
{
    /// <summary>Действие зафиксировано с фактическими изменениями связей.</summary>
    Committed,
    /// <summary>Ожидаемые конечные точки или версии связей изменились.</summary>
    Conflict,
    /// <summary>Текущие полномочия или серверная возможность записи недоступны.</summary>
    Denied,
    /// <summary>Повторно проверенное препятствие графа не позволяет создать связь.</summary>
    Obstructed,
    /// <summary>Запрошенный обмен порядком ничего не меняет.</summary>
    Unchanged
}

/// <summary>Одна фактически изменённая связь; null обозначает отсутствие до создания или после удаления.</summary>
public sealed record DocumentLinkChange(DocumentLinkRelation? Before, DocumentLinkRelation? After);

/// <summary>Ограниченные подтверждённые изменения; сопутствующие обновления прав и автоматической даты остаются под управлением исходных серверных правил.</summary>
public sealed record DocumentLinkReceipt(DocumentLinkOutcome Outcome, ImmutableArray<DocumentLinkChange> Changes,
    DocumentLinkCheck Check = DocumentLinkCheck.Available);

/// <summary>Независимые от поставщика правила ввода, общие для слоя приложения и SQL-адаптера.</summary>
public static class DocumentLinkRules
{
    /// <summary>Сохраняет отключённую хронологическую роль LinkTypeDialog; неизвестные и равные даты разрешают оба направления.</summary>
    public static bool CanChooseDirection(DocumentPropertySnapshot root, DocumentPropertySnapshot target, CatalogLinkDirection direction)
    {
        if (direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results)) return false;
        var rootDate = root.PersistedDate; var targetDate = target.PersistedDate;
        return rootDate is null || targetDate is null || (direction == CatalogLinkDirection.Results ? rootDate <= targetDate : targetDate <= rootDate);
    }
    /// <summary>Проверяет две зафиксированные конечные точки и явное направление основания и результата.</summary>
    public static void Validate(DocumentLinkProposal proposal)
    {
        Validate(proposal.Root); Validate(proposal.Target);
        if (proposal.Direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results) || proposal.FieldId is <= 0)
            throw new ArgumentException("Invalid relation direction/field.", nameof(proposal));
    }
    /// <summary>Проверяет реальный документ и непустой зафиксированный контекст доступа.</summary>
    public static void Validate(DocumentLinkScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(scope.Origin);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scope.DocumentId);
    }
    /// <summary>Удаление из общего всплывающего списка сохраняет исходный запрет удаления связи поля, принадлежащей форме.</summary>
    public static bool CanDelete(DocumentLinkSnapshot snapshot) => snapshot.Relation.FieldId is null && CanWrite(snapshot);
    /// <summary>Обмен остаётся в одном направлении и группе и не использует устаревший посторонний элемент дерева.</summary>
    public static bool CanSwap(DocumentLinkSnapshot first, DocumentLinkSnapshot second) => first.Scope == second.Scope &&
        first.Relation.Id != second.Relation.Id && first.Direction == second.Direction && first.Group == second.Group &&
        CanWrite(first) && CanWrite(second) && MatchesGroup(first) && MatchesGroup(second);
    /// <summary>Идентичность группы должна совпадать с сохранёнными полем и типом; устаревшая группа не меняет порядок посторонних строк.</summary>
    public static bool MatchesGroup(DocumentLinkSnapshot snapshot) => snapshot.Group switch
    {
        null => snapshot.Relation.FieldId is null,
        { Kind: DocumentLinkNodeKind.Field, Id: > 0 } field => snapshot.Relation.FieldId == field.Id,
        { Kind: DocumentLinkNodeKind.Type, Id: > 0 } type => snapshot.Relation.FieldId is null && snapshot.Target.Values.TypeId == type.Id,
        _ => false
    };
    /// <summary>Оба явных источника должны разрешать изменения; одна видимость не повышает права общей папки только для чтения.</summary>
    public static bool CanWrite(DocumentLinkSnapshot snapshot) => snapshot.Root.AllowedFields == DocumentPropertyFields.All &&
        snapshot.Target.AllowedFields == DocumentPropertyFields.All;
}
