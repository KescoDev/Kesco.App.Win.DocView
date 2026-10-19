using DocView.Domain;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Одно пользовательское действие общей истории; конкретные типы удерживают точные аргументы повтора.</summary>
public abstract record ArchiveHistoryEntry(int DocumentId)
{
    /// <summary>Несекретное описание для меню истории; тело документа и сообщения не удерживается.</summary>
    public abstract string Caption { get; }
}

/// <summary>Одно полное рабочее действие с фактическими переходами каждого затронутого документа и папки.</summary>
public sealed record WorkHistoryEntry(IReadOnlyList<WorkMembershipChange> Changes) : ArchiveHistoryEntry(Changes[0].DocumentId)
{
    /// <summary>Несекретное описание для меню истории; тело сообщения и документа не удерживается.</summary>
    public override string Caption => $"Изменение расположений: документов {Changes.Select(x => x.DocumentId).Distinct().Count()}, расположений {Changes.Count}";
}

/// <summary>Прежняя история сообщений фиксирует весь исходный диапазон, в том числе при начальной команде непрочтения только по максимуму.</summary>
public sealed record MessageHistoryEntry(MessageReadReceipt Receipt) : ArchiveHistoryEntry(Receipt.DocumentId)
{
    /// <inheritdoc />
    public override string Caption => $"{(Receipt.WasRead ? "Прочитано" : "Непрочитано")}: документ {DocumentId}, сотрудник {Receipt.EmployeeId}";
}

/// <summary>Действие принадлежности общего источника; повтор не получает обычные рабочие и корневые права владельца.</summary>
public sealed record SharedWorkHistoryEntry(SharedFolderKey Folder, IReadOnlyList<WorkMembershipChange> Changes) : ArchiveHistoryEntry(Changes[0].DocumentId)
{
    /// <inheritdoc />
    public override string Caption => $"Общая папка: документов {Changes.Count}";
}

/// <summary>История действий приложения, явно разрешённая взамен прежних рабочих ограничений; используется через WorkHistoryViewModel.</summary>
/// <remarks>50 LIFO actions in memory, each bounded to 10000 transitions. Actual changes clear redo; no-op additions do not.
/// End-work restores every removed placement and never reverses its incidental message reading.
/// Explicit/automatic message marks share these stacks and replay captured ranges through MessageReadService.
/// One provider transaction per work action; caller serializes calls and owns returned tasks. No retry or UI dependency.</remarks>
public sealed class WorkHistory(WorkBatchService service, ILogger<WorkHistory>? logger = null, MessageReadService? messages = null,
    SharedFolderService? shared = null, DocumentActionHistoryService? documents = null)
{
    private readonly List<ArchiveHistoryEntry> undo = [];
    private readonly List<ArchiveHistoryEntry> redo = [];
    /// <summary>Общий предел истории; старые записи отбрасываются без обращения к БД.</summary>
    public const int Capacity = 50;
    /// <summary>Неизменный снимок меню отмены от новых записей к старым.</summary>
    public IReadOnlyList<ArchiveHistoryEntry> Undo => undo.AsEnumerable().Reverse().ToArray();
    /// <summary>Неизменный снимок меню повтора от новых записей к старым.</summary>
    public IReadOnlyList<ArchiveHistoryEntry> Redo => redo.AsEnumerable().Reverse().ToArray();
    /// <summary>Регистрирует только новую принадлежность; дубликат не может отменить принадлежность более раннего действия.</summary>
    public void RecordAdded(WorkPlacementReceipt receipt)
    { if (receipt.Created) RecordChanges([new(receipt.DocumentId, receipt.Placement.Folder, true)]); }
    /// <summary>Немедленно регистрирует каждое подтверждённое сочетание сообщения; вызывающая сторона упорядочивает вызов с остальными операциями истории.</summary>
    public void RecordRead(MessageReadReceipt receipt)
    {
        if (messages is null) throw new InvalidOperationException("Message history provider is not configured.");
        MessageReadService.Validate(receipt); Record(new MessageHistoryEntry(receipt));
    }
    /// <summary>Регистрирует одно зафиксированное действие по квитанции транзакции поставщика, а не устаревшему снимку представления.</summary>
    public void RecordBatch(WorkBatchReceipt receipt)
    { if (receipt.Changes.Count > 0) RecordChanges(receipt.Changes); }
    /// <summary>Регистрирует только фактические переходы общей папки; каждый повтор перепроверяет текущее разрешение общего доступа.</summary>
    public void RecordShared(SharedFolderKey folder, WorkBatchReceipt receipt)
    {
        if (shared is null) throw new InvalidOperationException("Shared history provider is not configured.");
        if (receipt.Changes.Count == 0) return;
        if (receipt.Changes.Count > 100 || receipt.Changes.Any(x => x.Folder != folder.Membership)) throw new ArgumentException("Invalid shared history scope.");
        Record(new SharedWorkHistoryEntry(folder, Array.AsReadOnly(WorkBatchService.CaptureChanges(receipt.Changes))));
    }
    /// <summary>Регистрирует метаданные и редактируемых лиц как одно подтверждённое действие; отсутствие изменений сохраняет оба стека истории.</summary>
    public void RecordProperties(DocumentReadContext context, DocumentPropertySnapshot before, DocumentPropertyWrite receipt)
    {
        if (documents is null) throw new InvalidOperationException("Document history service is not configured.");
        if (documents.Capture(context, before, receipt) is { } entry) Record(entry);
    }
    /// <summary>Регистрирует безопасное действие собственной подписи; любое зафиксированное необратимое удаление всё равно очищает повторы.</summary>
    public void RecordSignature(DocumentSignatureSnapshot before, DocumentSignatureReceipt receipt, bool added)
    {
        if (documents is null) throw new InvalidOperationException("Document history service is not configured.");
        if (documents.Capture(before, receipt, added) is { } entry) Record(entry);
        else if (receipt.Outcome == DocumentSignatureOutcome.Committed) redo.Clear();
    }
    /// <summary>Регистрирует точные квитанции общих связей и порядка; неподдерживаемая отмена под управлением формы также аннулирует повторы.</summary>
    public void RecordLinks(DocumentLinkScope scope, DocumentLinkReceipt receipt, DocumentLinkProposal? creation = null, DocumentLinkNodeKey? group = null)
    {
        if (documents is null) throw new InvalidOperationException("Document history service is not configured.");
        if (documents.Capture(scope, receipt, creation, group) is { } entry) Record(entry);
        else if (receipt.Outcome == DocumentLinkOutcome.Committed) redo.Clear();
    }
    private void RecordChanges(IReadOnlyList<WorkMembershipChange> changes) =>
        Record(new WorkHistoryEntry(Array.AsReadOnly(WorkBatchService.CaptureChanges(changes))));
    private void Record(ArchiveHistoryEntry entry)
    { if (undo.Count == Capacity) undo.RemoveAt(0); undo.Add(entry); redo.Clear(); }
    /// <summary>Последовательно повторяет не более count записей; недоступность останавливает без извлечения записи. Повтор работы не меняет сообщения.</summary>
    /// <remarks>Earlier entries remain committed if a later entry fails, as in legacy multiple-undo.
    /// Confirmed results move stacks even when the desired membership already exists/does not exist.</remarks>
    public async Task<int> ReplayAsync(bool forward, int count, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if (count > Capacity) throw new ArgumentOutOfRangeException(nameof(count));
        var from = forward ? redo : undo; var to = forward ? undo : redo; int completed = 0;
        var watch = Stopwatch.StartNew();
        using var scope = logger?.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = forward ? "WorkHistory.Redo" : "WorkHistory.Undo", ["RequestedCount"] = count });
        logger?.LogInformation("Work history started");
        try
        {
            while (completed < count && from.Count > 0)
            {
                token.ThrowIfCancellationRequested(); var entry = from[^1];
                bool applied;
                ArchiveHistoryEntry replayed = entry;
                if (entry is DocumentLinkHistoryEntry link)
                {
                    var updated = await documents!.ReplayAsync(link, forward, token);
                    applied = updated is not null; if (updated is not null) replayed = updated;
                }
                else if (entry is DocumentLinkOrderHistoryEntry order)
                {
                    var updated = await documents!.ReplayAsync(order, token);
                    applied = updated is not null; if (updated is not null) replayed = updated;
                }
                else if (entry is DocumentPropertyHistoryEntry property)
                {
                    var updated = await documents!.ReplayAsync(property, forward, token);
                    applied = updated is not null; if (updated is not null) replayed = updated;
                }
                else if (entry is DocumentSignatureHistoryEntry signature)
                {
                    var updated = await documents!.ReplayAsync(signature, forward, token);
                    applied = updated is not null; if (updated is not null) replayed = updated;
                }
                else if (entry is SharedWorkHistoryEntry sharedWork)
                    applied = await shared!.ChangeAsync(sharedWork.Folder, sharedWork.Changes.Select(x => x with { Present = forward ? x.Present : !x.Present }).ToArray(), token) is not null;
                else if (entry is MessageHistoryEntry message)
                    applied = await messages!.ReplayAsync(message.Receipt, forward ? message.Receipt.WasRead : !message.Receipt.WasRead, token);
                else if (entry is WorkHistoryEntry work)
                {
                    applied = await service.ReplayAsync(work.Changes.Select(x => x with { Present = forward ? x.Present : !x.Present }).ToArray(), token) is not null;
                }
                else throw new InvalidOperationException("Unknown history entry.");
                if (!applied) break;
                from.RemoveAt(from.Count - 1); if (to.Count == Capacity) to.RemoveAt(0); to.Add(replayed); completed++;
            }
            return completed;
        }
        catch (OperationCanceledException) { logger?.LogInformation("Work history cancelled"); throw; }
        catch (Exception error) { logger?.LogError(error, "Work history failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger?.LogInformation("Work history ended: {CompletedCount}; elapsed {ElapsedMs} ms", completed, watch.ElapsedMilliseconds); }
    }
    /// <summary>Очищает только историю в памяти, в том числе после неопределённого ответа; документы и принадлежности не меняет.</summary>
    public void Clear() { undo.Clear(); redo.Clear(); }
}
