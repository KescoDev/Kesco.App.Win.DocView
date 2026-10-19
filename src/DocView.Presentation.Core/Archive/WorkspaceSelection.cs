using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Ограниченный выбор на страницах одного зафиксированного источника; снимки строк не предоставляют полномочий.</summary>
/// <remarks>Workspace owns this state on its presentation context. Context/order changes invalidate all
/// selections; page changes preserve explicitly selected identities. Provider commands recheck authorization.
/// Only the current page may propose new rows, preventing recycled or old-generation containers from selecting.
/// Refresh retains only the authoritative visible intersection, see DIV-055. No reads, WPF or background tasks.</remarks>
public sealed class WorkspaceSelection
{
    private readonly Dictionary<string,ArchiveDocumentRow> selected=new(StringComparer.Ordinal);
    private DocumentReadContext? context;
    private DocumentSort sort=DocumentSort.Default;
    /// <summary>Существующее пакетное ограничение Application, применённое ко всем страницам без неявного отбрасывания лишних строк.</summary>
    public const int MaximumCount=1000;
    /// <summary>Явно выбранные строки источника, включая другие страницы; вызывающие получают независимый снимок.</summary>
    public IReadOnlyList<ArchiveDocumentRow> Rows=>Array.AsReadOnly(selected.Values.ToArray());
    /// <summary>Число выбранных строк без выделения снимка команды при публикации прогресса интерфейса.</summary>
    public int Count=>selected.Count;
    /// <summary>Меняет поколение источника и порядка; пустой источник не сохраняет выбор.</summary>
    public void SetContext(DocumentReadContext? value,DocumentSort order)
    {if(value is null||!Equals(context,value)||!sort.Equals(order))selected.Clear();context=value;sort=order;}
    /// <summary>Атомарно заменяет только выбор текущей страницы, сохраняя идентификаторы других страниц того же источника.</summary>
    public void ReplaceVisible(IReadOnlyList<ArchiveDocumentRow> page,IReadOnlyList<ArchiveDocumentRow> choices)
    {
        if(context is null&&choices.Count>0)throw new InvalidOperationException("No current selection source.");
        if(choices.Any(row=>!page.Any(current=>ReferenceEquals(current,row)))||choices.Select(x=>x.AutomationId).Distinct().Count()!=choices.Count)
            throw new ArgumentException("Selection belongs to another page generation.");
        var pageIds=page.Select(x=>x.AutomationId).ToHashSet(StringComparer.Ordinal);
        int count=selected.Keys.Count(id=>!pageIds.Contains(id))+choices.Count;
        if(count>MaximumCount)throw new ArgumentException("Selection exceeds the application batch bound.");
        foreach(var id in pageIds)selected.Remove(id);foreach(var row in choices)selected[row.AutomationId]=row;
    }
    /// <summary>Сопоставляет сохранённые идентификаторы новым экземплярам строк текущей страницы без переноса прежних визуальных контейнеров.</summary>
    public IReadOnlyList<ArchiveDocumentRow> Visible(IReadOnlyList<ArchiveDocumentRow> page)=>page.Where(row=>selected.ContainsKey(row.AutomationId)).ToArray();
    /// <summary>Обновляет сохранённые метаданные текущей страницы; поздние и чужие страницы исключает контроллер владельца.</summary>
    public void ObservePage(IReadOnlyList<ArchiveDocumentRow> page)
    {foreach(var row in page)if(selected.ContainsKey(row.AutomationId))selected[row.AutomationId]=row;}
    /// <summary>После достоверного обновления или записи удаляет строки других страниц и отсутствующие строки без чтения скрытых метаданных.</summary>
    public void Reconcile(IReadOnlyList<ArchiveDocumentRow> page)
    {var ids=page.Select(x=>x.AutomationId).ToHashSet(StringComparer.Ordinal);foreach(var id in selected.Keys.Where(x=>!ids.Contains(x)).ToArray())selected.Remove(id);ObservePage(page);}
    /// <summary>Явная очистка пользователем или завершение владельца освобождают все сохранённые снимки строк.</summary>
    public void Clear()=>selected.Clear();
}
