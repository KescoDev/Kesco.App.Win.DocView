using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Неизменные источник, исполнитель и документы; источник вне Work не получает выдуманную принадлежность Work.</summary>
public sealed record CapturedMessageDocumentSelection
{
    /// <summary>Исходный контекст полномочий источника, независимый от последующей навигации.</summary>
    public DocumentReadContext Context { get; }
    /// <summary>Подтверждённый реальный отправитель; действие от чужого имени не заменяет эту личность.</summary>
    public int ActorId { get; }
    /// <summary>Исходный замещаемый владелец Work либо реальный оператор.</summary>
    public int ActingForEmployeeId => Context is WorkDocumentContext work ? work.Folder.EmployeeId : ActorId;
    /// <summary>Зафиксированные упорядоченные идентификаторы в пределах исходного контракта на 100 документов.</summary>
    public ImmutableArray<int> DocumentIds { get; }
    /// <summary>Только выбор Work с явными полномочиями управления разрешает исходную операцию SendAndDel.</summary>
    public WorkFolderKey? RemovalSource { get; }
    /// <summary>Проверяет и фиксирует только метаданные; DTO не даёт оснований предполагать полномочия и последствия.</summary>
    public CapturedMessageDocumentSelection(DocumentReadContext context, int actorId, IEnumerable<int> documentIds, bool canRemoveWork = false)
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId);
        if (!Supports(context)) throw new ArgumentException("Unsupported message source.", nameof(context));
        var ids = documentIds.ToImmutableArray();
        if (ids.Length is 0 or > 100 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Invalid message selection.", nameof(documentIds));
        if (canRemoveWork && context is not WorkDocumentContext) throw new ArgumentException("Work removal requires its actual source.", nameof(canRemoveWork));
        Context = context; ActorId = actorId; DocumentIds = ids;
        RemovalSource = canRemoveWork ? ((WorkDocumentContext)context).Folder : null;
    }
    /// <summary>Только допустимые для источника контексты БД; строки файлов, почты и факсов не представляются архивными документами.</summary>
    public static bool Supports(DocumentReadContext? context) => context is WorkDocumentContext or CatalogDocumentContext or DocumentNodeContext or SearchResultsContext or SharedDocumentContext;
    /// <inheritdoc />
    public override string ToString() => nameof(CapturedMessageDocumentSelection);
}
