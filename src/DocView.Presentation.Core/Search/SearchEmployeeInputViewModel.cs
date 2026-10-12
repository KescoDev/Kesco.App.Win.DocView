using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Source-position employee input with bounded asynchronous suggestions and explicit DIV-048 confirmation.</summary>
/// <remarks>Typing never edits the selected list. Enter applies a fully unambiguous multi-expression result in
/// one callback; an explicit popup choice applies one employee. One latest slot cancels stale input; at most
/// 32 sequential expression reads share a 30-second non-SQL budget. View owns tasks and disposes this controller.</remarks>
public sealed class SearchEmployeeInputViewModel(CatalogBrowser browser, Action<IReadOnlyList<LookupEntry>> apply) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation load = new();
    /// <summary>Unmodified input, also passed to the external chooser if the user explicitly opens it.</summary>
    public string Text { get; private set; } = "";
    /// <summary>At most eight distinct current suggestions; no full employee table is materialized.</summary>
    public IReadOnlyList<LookupEntry> Candidates { get; private set; } = [];
    /// <summary>The bounded candidate result cannot express all possible matches.</summary>
    public bool HasMore { get; private set; }
    /// <summary>A latest name-expression read is active.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Safe matching/validation feedback for the field editor.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Captures raw input and optional explicit Enter intent; a superseding input invalidates that intent.</summary>
    public Task InputAsync(string text, bool confirm = false)
    {
        Text = text; Candidates = []; HasMore = false;
        string[] expressions = text.Split([',', ';'], StringSplitOptions.None);
        return load.RunAsync(async token =>
        {
            if (text.Length > 4000 || expressions.Length > 32 || expressions.Any(x => x.Length > 200)) throw new ArgumentException("Слишком длинный список поиска сотрудников.");
            if (string.IsNullOrWhiteSpace(text)) return (Candidates: Array.Empty<LookupEntry>(), Unique: Array.Empty<LookupEntry>(), More: false, Complete: false);
            using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
            var candidates = new Dictionary<int, LookupEntry>(); var unique = new List<LookupEntry>(); bool complete = true, more = false;
            foreach (string expression in expressions)
            {
                if (string.IsNullOrWhiteSpace(expression)) { complete = false; continue; }
                var page = await browser.SearchEmployeesAsync(expression, new(0, 8), deadline.Token);
                if (page.Items.Count == 1 && !page.HasMore) unique.Add(page.Items[0]); else complete = false;
                foreach (var item in page.Items) { if (candidates.Count < 9) candidates.TryAdd(item.Id, item); else more = true; }
                more |= page.HasMore;
            }
            return (Candidates: candidates.Values.Take(8).ToArray(), Unique: unique.DistinctBy(x => x.Id).ToArray(), More: more || candidates.Count > 8, Complete: complete);
        }, result =>
        {
            Candidates = result.Candidates; HasMore = result.More;
            if (confirm && result.Complete && result.Unique.Length > 0) { apply(result.Unique); Status = "Сотрудники добавлены в условие."; }
            else Status = confirm ? "Уточните ввод или выберите сотрудника из подсказки/справочника." : "";
            Changed();
        }, error => { Status = error is ArgumentException ? "Проверьте длину и количество выражений поиска." : "Подсказки сотрудников недоступны."; Changed(); }, busy => { IsBusy = busy; Changed(); });
    }
    /// <summary>Applies only a currently visible suggestion after the user's explicit choice.</summary>
    public void Choose(LookupEntry entry)
    {
        if (IsBusy || !Candidates.Contains(entry)) return;
        apply([entry]); Status = "Сотрудник добавлен в условие."; Changed();
    }
    /// <summary>Invalidates input confirmation before an external chooser takes ownership of the interaction.</summary>
    public void Cancel() => load.Cancel();
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => load.DisposeAsync();
}
