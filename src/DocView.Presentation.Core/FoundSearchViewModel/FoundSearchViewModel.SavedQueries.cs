using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Saved-query lifecycle on the same owned command queue as search; portable MVVM state without WPF.</summary>
public sealed partial class FoundSearchViewModel
{
    private SavedQueryWrite? pendingOverwrite;
    private SavedQuerySnapshot? pendingDelete;
    /// <summary>Composition capability; unsupported visuals are never constructed.</summary>
    public bool SupportsSavedQueries => savedQueries is not null;
    /// <summary>Only the current bounded name page, with XML fetched separately on opening.</summary>
    public IReadOnlyList<SavedQuerySummary> SavedItems { get; private set; } = [];
    /// <summary>Original opened query, also the optimistic source snapshot for save/rename.</summary>
    public SavedQuerySnapshot? OpenedQuery { get; private set; }
    /// <summary>Monotonic count of confirmed saves in this controller; lets an owned View distinguish a new commit from an already opened snapshot.</summary>
    public long SavedWriteVersion { get; private set; }
    /// <summary>Offset into the name list; independent of document paging.</summary>
    public int SavedOffset { get; private set; }
    /// <summary>Look-ahead indicator for saved names.</summary>
    public bool SavedHasMore { get; private set; }
    /// <summary>Failed/uncertain mutations require an explicit refresh before another saved-query write.</summary>
    public bool SavedRequiresReconciliation { get; private set; }
    /// <summary>Captured overwrite/delete requires an explicit subsequent GUI action, never an automatic retry.</summary>
    public bool CanConfirmSavedChange => !IsBusy && !disposed && !SavedRequiresReconciliation &&
        (pendingOverwrite is not null || pendingDelete is not null);
    /// <summary>Safe visible state; names/XML are displayed by the editor rather than operational logs.</summary>
    public string SavedStatus { get; private set; } = "Откройте список сохранённых запросов.";
    /// <summary>Any name/XML edit invalidates the captured overwrite/delete decision.</summary>
    public void InvalidateSavedConfirmation()
    { pendingOverwrite = null; pendingDelete = null; Changed(); }
    /// <summary>Loads names lazily and reconciles an opened optimistic snapshot after uncertain writes.</summary>
    public Task RefreshSavedAsync(int offset = 0) => Submit(token => ReadSavedAsync(offset, token));
    /// <summary>Publishes a bounded authoritative name page without rebasing a stale editor onto changed database content.</summary>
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
    /// <summary>Reads original XML only for a selected name; it does not execute a search or replace found documents.</summary>
    public Task OpenSavedAsync(int id) => Submit(async token =>
    {
        OpenedQuery = await savedQueries!.ReadAsync(id, token);
        InvalidateSavedConfirmation(); InvalidateXmlReview();
        SavedStatus = OpenedQuery is null ? "Запрос недоступен или удалён." : "Запрос открыт. Выберите действие поиска.";
    });
    /// <summary>Captures editor data once; save-as ignores the source, rename keeps its original XML.</summary>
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
    /// <summary>Owns mutation quarantine, captures conflicts for explicit confirmation, and reconciles a confirmed commit.</summary>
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
    /// <summary>Retains actual separately completed source writes and explains partial effects without authorizing replay.</summary>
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
    /// <summary>Stages deletion of the opened unchanged query; no document/results are removed.</summary>
    public void RequestDeleteSaved()
    {
        if (IsBusy || disposed || SavedRequiresReconciliation || OpenedQuery is null) return;
        pendingOverwrite = null; pendingDelete = OpenedQuery;
        SavedStatus = "Подтвердите удаление открытого сохранённого запроса. Документы останутся."; Changed();
    }
    /// <summary>Executes only the exact staged decision, invalidated by any editor change.</summary>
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
    /// <summary>Translates provider-neutral outcomes into recovery actions without leaking persistence details.</summary>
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
