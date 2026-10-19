using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Жизненный цикл сохранённого запроса в собственной очереди команд поиска; состояние MVVM без зависимости от WPF.</summary>
public sealed partial class FoundSearchViewModel
{
    private SavedQueryWrite? pendingOverwrite;
    private SavedQuerySnapshot? pendingDelete;
    /// <summary>Возможность сборки зависимостей; неподдерживаемые визуальные элементы не создаются.</summary>
    public bool SupportsSavedQueries => savedQueries is not null;
    /// <summary>Только текущая ограниченная страница имён; XML читается отдельно при открытии.</summary>
    public IReadOnlyList<SavedQuerySummary> SavedItems { get; private set; } = [];
    /// <summary>Исходный открытый запрос, также снимок для оптимистической проверки сохранения и переименования.</summary>
    public SavedQuerySnapshot? OpenedQuery { get; private set; }
    /// <summary>Монотонное число подтверждённых сохранений контроллера; позволяет собственному представлению отличать новую запись от уже открытого снимка.</summary>
    public long SavedWriteVersion { get; private set; }
    /// <summary>Смещение списка имён, независимое от страниц документов.</summary>
    public int SavedOffset { get; private set; }
    /// <summary>Признак следующей порции сохранённых имён.</summary>
    public bool SavedHasMore { get; private set; }
    /// <summary>Ошибка или неизвестный исход изменения требуют явного обновления перед следующей записью сохранённого запроса.</summary>
    public bool SavedRequiresReconciliation { get; private set; }
    /// <summary>Зафиксированная перезапись или удаление требуют последующего явного действия интерфейса, а не автоматического повтора.</summary>
    public bool CanConfirmSavedChange => !IsBusy && !disposed && !SavedRequiresReconciliation &&
        (pendingOverwrite is not null || pendingDelete is not null);
    /// <summary>Безопасное видимое состояние; имена и XML показываются редактором, а не рабочими журналами.</summary>
    public string SavedStatus { get; private set; } = "Откройте список сохранённых запросов.";
    /// <summary>Любая правка имени или XML отменяет зафиксированное решение о перезаписи или удалении.</summary>
    public void InvalidateSavedConfirmation()
    { pendingOverwrite = null; pendingDelete = null; Changed(); }
    /// <summary>Отложенно загружает имена и сверяет открытый оптимистический снимок после записи с неизвестным исходом.</summary>
    public Task RefreshSavedAsync(int offset = 0) => Submit(token => ReadSavedAsync(offset, token));
    /// <summary>Публикует ограниченную достоверную страницу имён без переноса устаревшего редактора на изменённые данные базы.</summary>
    private async Task ReadSavedAsync(int offset, CancellationToken token)
    {
        var page = await savedQueries!.ListAsync(new(offset), token);
        var source = OpenedQuery is null ? null : await savedQueries.ReadAsync(OpenedQuery.Id, token);
        bool changed = OpenedQuery is not null && source != OpenedQuery;
        SavedItems = page.Items; SavedOffset = offset; SavedHasMore = page.HasMore;
        // Do not silently rebase a stale editor onto another session's XML and thereby authorize overwriting it.
        if (changed) OpenedQuery = null;
        SavedRequiresReconciliation = false; pendingOverwrite = null; pendingDelete = null;
        SavedStatus = changed ? "Открытый запрос изменён или удалён. Откройте его заново; редактор сохранён." : "Список сохранённых запросов обновлён.";
    }
    /// <summary>Читает исходный XML только выбранного имени; не выполняет поиск и не заменяет найденные документы.</summary>
    public Task OpenSavedAsync(int id) => Submit(async token =>
    {
        OpenedQuery = await savedQueries!.ReadAsync(id, token);
        InvalidateSavedConfirmation(); InvalidateXmlReview();
        SavedStatus = OpenedQuery is null ? "Запрос недоступен или удалён." : "Запрос открыт. Выберите действие поиска.";
    });
    /// <summary>Однократно фиксирует данные редактора; сохранение под новым именем игнорирует источник, переименование сохраняет исходный XML.</summary>
    public Task SaveQueryAsync(string name, string xml, bool saveAs = false, bool renameOnly = false)
    {
        if (IsBusy || disposed || SavedRequiresReconciliation || savedQueries is null) return Task.CompletedTask;
        SavedQueryWrite request;
        try
        {
            if (renameOnly && OpenedQuery is null) throw new ArgumentException("Сначала откройте запрос.");
            request = new(name, renameOnly ? OpenedQuery!.Xml : xml, saveAs ? null : OpenedQuery, renameOnly: renameOnly);
        }
        catch (ArgumentException error) { SavedStatus = error.Message; Changed(); return Task.CompletedTask; }
        InvalidateSavedConfirmation();
        return Submit(token => WriteSavedAsync(request, token));
    }
    /// <summary>Управляет блокировкой изменений с неизвестным исходом, фиксирует конфликты для явного подтверждения и сверяет подтверждённую запись.</summary>
    private async Task WriteSavedAsync(SavedQueryWrite request, CancellationToken token)
    {
        SavedRequiresReconciliation = true;
        SavedQueryReceipt receipt;
        try { receipt = await savedQueries!.SaveAsync(request, token); }
        catch (ArgumentException) { SavedRequiresReconciliation = false; SavedStatus = "XML невалиден: исправьте структуру перед сохранением."; return; }
        catch (SavedQueryException error)
        { RetainSavedPartial(request, error.ConfirmedSteps, error.ConfirmedSourceId); throw; }
        catch (SavedQueryCanceledException error)
        { RetainSavedPartial(request, error.ConfirmedSteps, error.ConfirmedSourceId); throw; }
        SavedRequiresReconciliation = false;
        if (receipt.Outcome == SavedQueryOutcome.NameConflict)
        {
            pendingOverwrite = new(request.Name, request.Xml, request.Source, receipt.Conflict, request.RenameOnly);
            SavedStatus = "Запрос с таким именем уже существует. Подтвердите его перезапись или измените имя."; return;
        }
        if (receipt.Outcome != SavedQueryOutcome.Completed) { SavedStatus = DescribeSavedOutcome(receipt.Outcome); return; }
        // A committed snapshot is retained even if the following list read is cancelled or fails.
        OpenedQuery = new(receipt.Id!.Value, request.Name, request.Xml); SavedWriteVersion++; SavedRequiresReconciliation = true;
        await ReadSavedAsync(0, token); SavedStatus = "Запрос сохранён.";
    }
    /// <summary>Сохраняет фактические отдельно завершённые записи источника и объясняет частичные последствия без разрешения повтора.</summary>
    private void RetainSavedPartial(SavedQueryWrite request, SavedQueryConfirmedSteps steps, int? sourceId)
    {
        SavedRequiresReconciliation = true;
        if (steps.HasFlag(SavedQueryConfirmedSteps.SourceWritten) && sourceId is > 0)
            OpenedQuery = new(sourceId.Value, request.Name, request.Xml);
        SavedStatus = steps.HasFlag(SavedQueryConfirmedSteps.SourceWritten)
            ? "Запрос записан, но операция перезаписи не завершена. Обновите список перед следующим действием."
            : steps.HasFlag(SavedQueryConfirmedSteps.ConflictDeleted)
                ? "Прежний запрос с выбранным именем удалён, сохранение не подтверждено. Обновите список; текст редактора сохранён."
                : "Результат записи не подтверждён. Обновите список перед следующим действием.";
    }
    /// <summary>Готовит удаление открытого неизменённого запроса; документы и результаты не удаляются.</summary>
    public void RequestDeleteSaved()
    {
        if (IsBusy || disposed || SavedRequiresReconciliation || OpenedQuery is null) return;
        pendingOverwrite = null; pendingDelete = OpenedQuery;
        SavedStatus = "Подтвердите удаление открытого сохранённого запроса. Документы останутся."; Changed();
    }
    /// <summary>Выполняет только точное подготовленное решение, отменяемое любой правкой редактора.</summary>
    public Task ConfirmSavedChangeAsync()
    {
        if (!CanConfirmSavedChange) return Task.CompletedTask;
        var overwrite = pendingOverwrite; var delete = pendingDelete; InvalidateSavedConfirmation();
        return Submit(async token =>
        {
            if (overwrite is not null) { await WriteSavedAsync(overwrite, token); return; }
            SavedRequiresReconciliation = true;
            var receipt = await savedQueries!.DeleteAsync(delete!, token);
            SavedRequiresReconciliation = false;
            if (receipt.Outcome != SavedQueryOutcome.Completed) { SavedStatus = DescribeSavedOutcome(receipt.Outcome); return; }
            OpenedQuery = null; SavedRequiresReconciliation = true; await ReadSavedAsync(0, token); SavedStatus = "Запрос удалён.";
        });
    }
    /// <summary>Преобразует независимые от поставщика исходы в действия восстановления без раскрытия деталей хранения.</summary>
    private static string DescribeSavedOutcome(SavedQueryOutcome outcome) => outcome switch
    {
        SavedQueryOutcome.Changed => "Запрос изменён другим сеансом. Обновите список и откройте его заново.",
        SavedQueryOutcome.Missing => "Запрос недоступен или удалён. Обновите список.",
        SavedQueryOutcome.NoOperator => "Текущий сотрудник не определён. Запрос не изменён.",
        SavedQueryOutcome.AmbiguousName => "Найдено несколько запросов с таким именем. Выберите другое имя.",
        SavedQueryOutcome.EncodingUnsupported => "Кодировка или размер поля БД не позволяет сохранить исходный текст. Запрос не изменён.",
        _ => "Запрос не изменён. Обновите список."
    };
}
