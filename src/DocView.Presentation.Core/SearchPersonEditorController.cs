using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One exact person token; read-only name resolution does not rewrite, deduplicate or delete imported identities.</summary>
public sealed class SearchPersonDraftRow : INotifyPropertyChanged
{
    /// <summary>Unchanged original token or an explicitly added positive ID.</summary>
    public string Token { get; }
    /// <summary>Positive identity eligible for viewport name resolution.</summary>
    public int? Id { get; }
    /// <summary>Resolved short name or explicit code fallback.</summary>
    public string Caption { get; private set; }
    /// <summary>Whether a name read or explicit selection supplied the caption.</summary>
    public bool NameResolved { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    internal SearchPersonDraftRow(string token)
    { Token = token; Id = int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : null; Caption = token.Length == 0 ? "(пустой исходный код)" : $"Код {token}"; }
    internal void Resolve(string caption) { Caption = caption; NameResolved = true; PropertyChanged?.Invoke(this, new(nameof(Caption))); }
}

/// <summary>Portable source PersonListNewSearchForm/PersonBlock state with explicit recent-use side effects.</summary>
/// <remarks>Hints and visible names have separate latest read slots. Explicit choices use one capacity-one queue
/// and one consumer; duplicate concurrent commands share its accepted task. Choice edits the detached list before
/// remembering it, matching legacy; history failure never silently removes the choice. Cancel of the parent does
/// not undo already committed history. Shutdown cancels/drains all owned work; no automatic mutation retries.</remarks>
public sealed class SearchPersonEditorController : INotifyPropertyChanged, IAsyncDisposable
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
    /// <summary>Detached ordered selected tokens, including unknown/invalid imported entries.</summary>
    public ObservableCollection<SearchPersonDraftRow> Items { get; } = [];
    /// <summary>Source AND/OR mode, applied only when no hidden attribute criteria are active.</summary>
    public bool Every { get; set; }
    /// <summary>Source advanced groups are hidden; existing nonempty attributes disable editing the simple list.</summary>
    public bool HasHiddenConstraints { get; }
    /// <summary>At most ten recent-person suggestions; these are not the complete external directory.</summary>
    public IReadOnlyList<LookupEntry> Candidates { get; private set; } = [];
    /// <summary>More than ten candidates requires the separate full-directory chooser.</summary>
    public bool HasMore { get; private set; }
    /// <summary>An explicit choice and its recent-use writes are executing.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Source recent hints are loading.</summary>
    public bool HintsBusy { get; private set; }
    /// <summary>Advances on an explicit accepted selection, allowing the source input to clear after choice even if history fails.</summary>
    public long SelectionVersion { get; private set; }
    /// <summary>Safe recent/history feedback; no provider SQL or person details enter operational error text.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Captures the source input and visibility rule without querying or updating recents.</summary>
    public SearchPersonEditorController(SearchEditorOption option, CatalogBrowser browser)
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
    /// <summary>Loads recent suggestions on input changes without editing the list or history.</summary>
    public Task InputAsync(string text)
    {
        if (HasHiddenConstraints || IsBusy || disposed) return Task.CompletedTask;
        hintRevision++; return ReadHintsAsync(text);
    }
    /// <summary>Resolves a Find action to unique recent choice, bounded popup, or external chooser without stale-input effects.</summary>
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
    /// <summary>Accepts one explicit current hint; a superseded or busy hint cannot alter the draft.</summary>
    public Task ChooseHintAsync(LookupEntry entry) => HintsBusy || !Candidates.Contains(entry) ? Task.CompletedTask : AddAsync([entry]);
    /// <summary>Captures explicit chooser results and serializes the original recent-use side effects after list publication.</summary>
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
    /// <summary>Removes only explicit selected rows; recent-use history is independent and remains unchanged.</summary>
    public void Remove(IEnumerable<SearchPersonDraftRow> rows)
    { if (HasHiddenConstraints || IsBusy) return; foreach (var row in rows.ToArray()) changed |= Items.Remove(row); Changed(); }
    /// <summary>Resolves only realized selected IDs; stale completions cannot recreate removed rows.</summary>
    public Task ResolveNamesAsync(IEnumerable<SearchPersonDraftRow> visible)
    {
        var captured = visible.Where(Items.Contains).Distinct().Take(100).ToArray();
        var ids = captured.Where(x => x.Id is > 0).Select(x => x.Id!.Value).Distinct().ToArray();
        return names.RunAsync(ct => browser.SearchPersonNamesAsync(ids, ct), result =>
        { foreach (var row in captured.Where(Items.Contains)) { var entry = result.FirstOrDefault(e => e.Id == row.Id); if (entry is not null) row.Resolve(entry.Caption); } },
        _ => { Status = "Имена лиц недоступны. Исходные коды сохранены."; Changed(); }, _ => { });
    }
    /// <summary>Invalidates hints and any pending Find intent before another interaction takes ownership.</summary>
    public void CancelHints() { hintRevision++; hints.Cancel(); Candidates = []; HasMore = false; Changed(); }
    /// <summary>Returns only the simple-list patch; hidden attributes are never included and therefore survive untouched.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        if (IsBusy) throw new InvalidOperationException("Дождитесь завершения выбора лица.");
        var result = new Dictionary<string, string> { ["value"] = changed ? string.Join(',', Items.Select(x => x.Token)) : original };
        if (!HasHiddenConstraints && Every != initialEvery) result["mode"] = Every ? "and" : "or";
        return result;
    }
    /// <summary>One presentation-context consumer observes every recent-use outcome and completes the accepted choice task.</summary>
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
        // All read slots become closed immediately; a slow hint provider must not leave name resolution active.
        var hintShutdown = hints.DisposeAsync().AsTask();
        var nameShutdown = names.DisposeAsync().AsTask();
        await Task.WhenAll(hintShutdown, nameShutdown);
        if (consumer is not null) await consumer;
        lifetime.Dispose();
    }
}
