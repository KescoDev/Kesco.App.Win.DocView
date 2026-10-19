using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Один точный элемент лица; разрешение имени только для чтения не переписывает, не объединяет и не удаляет импортированные идентификаторы.</summary>
public sealed class SearchPersonDraftRow : INotifyPropertyChanged
{
    /// <summary>Неизменённый исходный элемент или явно добавленный положительный идентификатор.</summary>
    public string Token { get; }
    /// <summary>Положительный идентификатор, для которого допустимо разрешение имени в области просмотра.</summary>
    public int? Id { get; }
    /// <summary>Разрешённое краткое имя либо явно указанный код при его отсутствии.</summary>
    public string Caption { get; private set; }
    /// <summary>Получена ли подпись чтением имени или явным выбором.</summary>
    public bool NameResolved { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    internal SearchPersonDraftRow(string token)
    { Token = token; Id = int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : null; Caption = token.Length == 0 ? "(пустой исходный код)" : $"Код {token}"; }
    internal void Resolve(string caption) { Caption = caption; NameResolved = true; PropertyChanged?.Invoke(this, new(nameof(Caption))); }
}

/// <summary>Независимое от среды состояние PersonListNewSearchForm и PersonBlock исходной системы с явной записью недавнего использования.</summary>
/// <remarks>Hints and visible names have separate latest read slots. Explicit choices use one capacity-one queue
/// and one consumer; duplicate concurrent commands share its accepted task. Choice edits the detached list before
/// remembering it, matching legacy; history failure never silently removes the choice. Cancel of the parent does
/// not undo already committed history. Shutdown cancels/drains all owned work; no automatic mutation retries.</remarks>
public sealed class SearchPersonEditorViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CatalogBrowser browser;
    private readonly string original;
    private readonly bool initialEvery;
    private readonly LatestOperation hints = new(), names = new();
    private readonly Channel<Func<CancellationToken, Task>> choices = Channel.CreateBounded<Func<CancellationToken, Task>>(1);
    private readonly CancellationTokenSource lifetime = new();
    private Task? consumer, disposal;
    private Task active = Task.CompletedTask;
    private TaskCompletionSource? completion;
    private bool changed, disposed;
    private long hintRevision;
    /// <summary>Независимый упорядоченный набор выбранных элементов, включая неизвестные и недопустимые импортированные записи.</summary>
    public ObservableCollection<SearchPersonDraftRow> Items { get; } = [];
    /// <summary>Исходный режим И/ИЛИ, применяемый только при отсутствии активных скрытых условий атрибутов.</summary>
    public bool Every { get; set; }
    /// <summary>Расширенные группы исходной системы скрыты; непустые существующие атрибуты запрещают правку простого списка.</summary>
    public bool HasHiddenConstraints { get; }
    /// <summary>Не более десяти подсказок недавних лиц; не являются полным внешним справочником.</summary>
    public IReadOnlyList<LookupEntry> Candidates { get; private set; } = [];
    /// <summary>При числе кандидатов более десяти требуется отдельное окно полного справочника.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Выполняется явный выбор и запись недавнего использования.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Загружаются подсказки недавних элементов источника.</summary>
    public bool HintsBusy { get; private set; }
    /// <summary>Изменяется при явно принятом выборе, позволяя очистить исходный ввод после выбора даже при ошибке истории.</summary>
    public long SelectionVersion { get; private set; }
    /// <summary>Безопасный результат недавних элементов и истории; рабочий текст ошибки не содержит SQL поставщика и сведений о лице.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Фиксирует исходный ввод и правило видимости без запроса и обновления недавних элементов.</summary>
    public SearchPersonEditorViewModel(SearchEditorOption option, CatalogBrowser browser)
    {
        if (option.Name != "ЛицаКонтрагенты") throw new ArgumentException("Expected a person-list criterion.");
        this.browser = browser; original = option.Attributes.GetValueOrDefault("value") ?? "";
        if (original.Length > 110000) throw new ArgumentException("Список лиц слишком большой.");
        var tokens = original.Length == 0 ? [] : original.Split(',');
        if (tokens.Length > 10000) throw new ArgumentException("Список лиц слишком большой.");
        foreach (string token in tokens) Items.Add(new(token));
        initialEvery = Every = string.Equals(option.Attributes.GetValueOrDefault("mode"), "and", StringComparison.OrdinalIgnoreCase);
        string[] hidden = ["PersonOrganization", "PersonPhysical", "PersonBank", "PersonCheck", "PersonUncheck", "PersonArea", "PersonUsers", "PersonOPForma", "PersonThemes", "PersonAnyBusinessProject", "PersonBusinessProject", "PersonNullBusinessProject"];
        HasHiddenConstraints = hidden.Any(key => !string.IsNullOrEmpty(option.Attributes.GetValueOrDefault(key)));
        if (HasHiddenConstraints) Status = "Сохранены дополнительные ограничения лиц; простой список недоступен для изменения.";
    }
    /// <summary>Загружает недавние подсказки при изменении ввода без правки списка и истории.</summary>
    public Task InputAsync(string text)
    {
        if (HasHiddenConstraints || IsBusy || disposed) return Task.CompletedTask;
        hintRevision++; return ReadHintsAsync(text);
    }
    /// <summary>Сводит действие поиска к единственному недавнему выбору, ограниченному списку или внешнему окну выбора без последствий устаревшего ввода.</summary>
    /// <returns>Null if superseded; true requests the external directory, false leaves the current suggestions/choice visible.</returns>
    public async Task<bool?> FindAsync(string text)
    {
        if (HasHiddenConstraints || IsBusy || disposed) return null;
        long revision = ++hintRevision; bool loaded = false;
        await ReadHintsAsync(text, () => loaded = true);
        if (!loaded || disposed || revision != hintRevision) return null;
        if (Candidates.Count == 1 && !HasMore) { await AddAsync([Candidates[0]]); return false; }
        return HasMore || Candidates.Count == 0;
    }
    private Task ReadHintsAsync(string text, Action? loaded = null)
    {
        Candidates = []; HasMore = false;
        return hints.RunAsync(ct => browser.RecentPersonsAsync(text, new(0, 10), ct), page =>
        { Candidates = page.Items; HasMore = page.HasMore; loaded?.Invoke(); Changed(); },
        _ => { Status = "Список недавно использованных лиц недоступен."; Changed(); }, busy => { HintsBusy = busy; Changed(); });
    }
    /// <summary>Принимает одну явную текущую подсказку; заменённая или занятая подсказка не меняет черновик.</summary>
    public Task ChooseHintAsync(LookupEntry entry) => HintsBusy || !Candidates.Contains(entry) ? Task.CompletedTask : AddAsync([entry]);
    /// <summary>Фиксирует явные результаты окна выбора и последовательно выполняет исходную запись недавнего использования после публикации списка.</summary>
    public Task AddAsync(IReadOnlyList<LookupEntry> entries)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (HasHiddenConstraints) return Task.CompletedTask; if (IsBusy) return active;
        var captured = entries.ToArray();
        if (captured.Length > 10000 || captured.Any(e => e.Id <= 0 || string.IsNullOrEmpty(e.Caption))) throw new ArgumentException("Недопустимый выбор лиц.");
        var unique = captured.DistinctBy(e => e.Id).ToArray();
        if (unique.Length == 0) return Task.CompletedTask;
        if (Items.Count + unique.Count(e => Items.All(row => row.Id != e.Id)) > 10000) throw new ArgumentException("Список лиц слишком большой.");
        CancelHints(); IsBusy = true; completion = new(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task;
        if (!choices.Writer.TryWrite(async token =>
        {
            foreach (var entry in unique)
            {
                var row = Items.FirstOrDefault(x => x.Id == entry.Id);
                if (row is null) { row = new(entry.Id.ToString(CultureInfo.InvariantCulture)); Items.Add(row); changed = true; }
                row.Resolve(entry.Caption);
            }
            SelectionVersion++;
            bool remembered = true;
            foreach (var entry in unique) { token.ThrowIfCancellationRequested(); remembered &= await browser.RememberSearchPersonAsync(entry.Id, token); }
            Status = remembered ? "Лица выбраны." : "Лица выбраны, но часть истории использования не обновлена.";
        })) throw new InvalidOperationException("Person choice queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    /// <summary>Удаляет только явно выбранные строки; независимая история недавнего использования остаётся неизменной.</summary>
    public void Remove(IEnumerable<SearchPersonDraftRow> rows)
    { if (HasHiddenConstraints || IsBusy) return; foreach (var row in rows.ToArray()) changed |= Items.Remove(row); Changed(); }
    /// <summary>Разрешает только реализованные выбранные идентификаторы; устаревшее завершение не может восстановить удалённые строки.</summary>
    public Task ResolveNamesAsync(IEnumerable<SearchPersonDraftRow> visible)
    {
        var captured = visible.Where(Items.Contains).Distinct().Take(100).ToArray();
        var ids = captured.Where(x => x.Id is > 0).Select(x => x.Id!.Value).Distinct().ToArray();
        return names.RunAsync(ct => browser.SearchPersonNamesAsync(ids, ct), result =>
        { foreach (var row in captured.Where(Items.Contains)) { var entry = result.FirstOrDefault(e => e.Id == row.Id); if (entry is not null) row.Resolve(entry.Caption); } },
        _ => { Status = "Имена лиц недоступны. Исходные коды сохранены."; Changed(); }, _ => { });
    }
    /// <summary>Сбрасывает подсказки и ожидающее намерение поиска до перехода владения к другому взаимодействию.</summary>
    public void CancelHints() { hintRevision++; hints.Cancel(); Candidates = []; HasMore = false; Changed(); }
    /// <summary>Возвращает только изменение простого списка; скрытые атрибуты не включаются и остаются нетронутыми.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        if (IsBusy) throw new InvalidOperationException("Дождитесь завершения выбора лица.");
        var result = new Dictionary<string, string> { ["value"] = changed ? string.Join(',', Items.Select(x => x.Token)) : original };
        if (!HasHiddenConstraints && Every != initialEvery) result["mode"] = Every ? "and" : "or";
        return result;
    }
    /// <summary>Единственный обработчик контекста представления наблюдает каждый исход записи недавнего использования и завершает задачу принятого выбора.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var action in choices.Reader.ReadAllAsync())
        {
            var accepted = completion!;
            try { await action(lifetime.Token); }
            catch (OperationCanceledException) { Status = "Обновление истории отменено; уже выбранные лица сохранены в редакторе."; }
            catch (Exception) { Status = "Лица выбраны, но результат записи истории не подтверждён. Автоматического повтора нет."; }
            finally { IsBusy = false; Changed(); accepted.TrySetResult(); }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        disposed = true; lifetime.Cancel(); choices.Writer.TryComplete();
        // Все места чтения немедленно закрываются; медленный поставщик подсказок не должен оставлять определение имени активным.
        var hintShutdown = hints.DisposeAsync().AsTask();
        var nameShutdown = names.DisposeAsync().AsTask();
        await Task.WhenAll(hintShutdown, nameShutdown);
        if (consumer is not null) await consumer;
        lifetime.Dispose();
    }
}
