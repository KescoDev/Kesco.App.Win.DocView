using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимое состояние MVVM окна SelectTypeDialog: справочник именованных типов слева, непосредственные потомки и синонимы каталога справа.</summary>
/// <remarks>The View owns and awaits actions. Two latest slots bound directory/related reads to one each;
/// each replacement cancels obsolete work and invalidates late results. No UI APIs, editor mutations or SQL.
/// A single captured-parent read publishes both related pages. Disposal drains both owned slots.</remarks>
public sealed class DocumentTypePickerViewModel(CatalogBrowser browser) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation directory = new(), relations = new();
    private bool directoryBusy, relatedBusy, relatedReady;
    private int? parent;
    private string search = "";
    private long selectionRevision;
    private Task relatedTask = Task.CompletedTask;
    /// <summary>Ограниченная основная порция именованных типов без безымянных групп синонимов.</summary>
    public IReadOnlyList<LookupEntry> Items { get; private set; } = [];
    /// <summary>Непосредственные потомки текущего родителя без рекурсивного создания объектов.</summary>
    public LookupPage Children { get; private set; } = new([], false);
    /// <summary>Другие именованные потомки безымянной группы синонимов родителя.</summary>
    public LookupPage Similar { get; private set; } = new([], false);
    /// <summary>Явная строка для возврата по OK; допускается выбор из связанного раздела.</summary>
    public LookupEntry? Selection { get; private set; }
    /// <summary>Родитель основного списка, связанные разделы которого сохраняются после одиночного щелчка по связанному элементу.</summary>
    public int? ParentId => parent;
    /// <summary>Смещение порции основного справочника для видимых средств перелистывания.</summary>
    public int Offset { get; private set; }
    /// <summary>Смещение порции непосредственных потомков.</summary>
    public int ChildrenOffset { get; private set; }
    /// <summary>Смещение порции похожих типов.</summary>
    public int SimilarOffset { get; private set; }
    /// <summary>Наличие дополнительной порции основного справочника.</summary>
    public bool HasMore { get; private set; }
    /// <summary>По умолчанию отражает наличие любых непосредственных потомков, включая невидимые безымянные группы; дальнейшая смена флажка явная.</summary>
    public bool IncludeDescendants { get; set; }
    /// <summary>Явный выбор раскрытия похожих типов, независимый от раскрытия потомков.</summary>
    public bool IncludeSimilar { get; set; }
    /// <summary>Выполняется чтение выбора; OK отключён до получения зафиксированных наблюдений родителя.</summary>
    public bool IsBusy => directoryBusy || relatedBusy;
    /// <summary>Загружается замена основного справочника; загрузка только связанных данных допускает новое основное выделение.</summary>
    public bool IsDirectoryLoading => directoryBusy;
    /// <summary>Загружаются связанные наблюдения; старые связанные строки недоступны для выбора.</summary>
    public bool IsRelatedLoading => relatedBusy;
    /// <summary>Истина только для всё ещё актуальной явной строки и успешно загруженных связанных разделов.</summary>
    public bool CanApply => !IsBusy && relatedReady && Selection is not null;
    /// <summary>Безопасные сведения о загрузке и ошибке для подсказки или временного сообщения внизу представления.</summary>
    public string Status { get; private set; } = "Выберите тип документа.";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Загружает первую порцию справочника с буквальным фильтром и очищает устаревшие наблюдения строк и связей.</summary>
    public Task SearchAsync(string text) { search = text; return ReadMainAsync(0); }
    /// <summary>Меняет ограниченную основную порцию без автоматического выделения первой строки.</summary>
    public Task PageAsync(int direction) => direction is -1 or 1 ? ReadMainAsync(direction < 0 ? Math.Max(0, Offset - 100) : HasMore ? checked(Offset + 100) : Offset) : Task.CompletedTask;
    private Task ReadMainAsync(int offset)
    {
        InvalidateSelection();
        return directory.RunAsync(ct => browser.TypeLookupAsync(DocumentTypeLookupSection.All, null, search, new(offset), ct),
            page => { Items = page.Items; Offset = offset; HasMore = page.HasMore; Status = "Выберите тип документа."; Changed(); }, Failed,
            busy => { directoryBusy = busy; Changed(); });
    }
    /// <summary>Выбирает только загруженную строку; основная строка отложенно загружает два связанных раздела.</summary>
    /// <remarks>Related single-click returns that row with the current checkbox choices, preserving source interaction.</remarks>
    public Task SelectAsync(LookupEntry item, DocumentTypeLookupSection section)
    {
        var page = section switch { DocumentTypeLookupSection.All => Items, DocumentTypeLookupSection.Children => Children.Items, DocumentTypeLookupSection.Similar => Similar.Items, _ => throw new ArgumentOutOfRangeException(nameof(section)) };
        if (directoryBusy || !page.Contains(item)) throw new ArgumentException("Type is not in the current directory section.");
        if (section != DocumentTypeLookupSection.All)
        { if (relatedBusy || !relatedReady) throw new InvalidOperationException("Related type observations are not ready."); Selection = item; Changed(); return Task.CompletedTask; }
        selectionRevision++; parent = item.Id; Selection = item; ChildrenOffset = SimilarOffset = 0; Children = new([], false); Similar = new([], false); relatedReady = false; Changed();
        return ReadRelatedAsync(true);
    }
    /// <summary>Перелистывает один связанный раздел; основной родитель сохраняется, а удалённое связанное выделение возвращается к этому явному родителю.</summary>
    public Task RelatedPageAsync(DocumentTypeLookupSection section, int direction)
    {
        if (parent is null || direction is not (-1 or 1) || section == DocumentTypeLookupSection.All) return Task.CompletedTask;
        if (section == DocumentTypeLookupSection.Children) ChildrenOffset = direction < 0 ? Math.Max(0, ChildrenOffset - 100) : Children.HasMore ? checked(ChildrenOffset + 100) : ChildrenOffset;
        else if (section == DocumentTypeLookupSection.Similar) SimilarOffset = direction < 0 ? Math.Max(0, SimilarOffset - 100) : Similar.HasMore ? checked(SimilarOffset + 100) : SimilarOffset;
        else throw new ArgumentOutOfRangeException(nameof(section));
        Selection = Items.FirstOrDefault(x => x.Id == parent); relatedReady = false; return ReadRelatedAsync(false);
    }
    private Task ReadRelatedAsync(bool resetDefault)
    {
        int captured = parent!.Value; int childOffset = ChildrenOffset, similarOffset = SimilarOffset;
        return relatedTask = relations.RunAsync(ct => browser.TypeRelatedAsync(captured, new(childOffset), new(similarOffset), ct), pages =>
        {
            Children = pages.Children; Similar = pages.Similar; relatedReady = true; if (resetDefault) IncludeDescendants = pages.HasChildren;
            Status = "Выберите тип и нажмите OK."; Changed();
        },
        error => { relatedReady = false; Children = new([], false); Similar = new([], false); Failed(error); }, busy => { relatedBusy = busy; Changed(); });
    }
    /// <summary>По двойному щелчку находит связанный элемент в основном справочнике без загрузки всех порций типов.</summary>
    public async Task FocusTypeAsync(LookupEntry item, DocumentTypeLookupSection section)
    {
        var page = section switch { DocumentTypeLookupSection.Children => Children.Items, DocumentTypeLookupSection.Similar => Similar.Items, _ => throw new ArgumentException("A related section is required.") };
        if (IsBusy || !page.Contains(item)) throw new ArgumentException("Type is not in the current related page.");
        InvalidateSelection(); long revision = selectionRevision; search = ""; LookupEntry? located = null;
        await directory.RunAsync(async ct =>
        {
            var offset = await browser.LocateTypeLookupAsync(item.Id, ct); if (offset is null) throw new InvalidDataException("Selected type disappeared.");
            return (Page: await browser.TypeLookupAsync(DocumentTypeLookupSection.All, null, "", new(offset.Value), ct), Offset: offset.Value);
        }, result =>
           {
               Items = result.Page.Items; Offset = result.Offset; HasMore = result.Page.HasMore; located = Items.FirstOrDefault(x => x.Id == item.Id);
               if (located is null) { Status = "Тип недоступен. Выберите другой тип."; Changed(); } else Changed();
           }, Failed, busy => { directoryBusy = busy; Changed(); });
        if (revision == selectionRevision && located is not null && Items.Contains(located)) await SelectAsync(located, DocumentTypeLookupSection.All);
    }
    /// <summary>Возвращает отдельный результат выбора только после полных актуальных наблюдений; дальнейшая публикация черновика принадлежит вызывающему.</summary>
    public DocumentTypeLookupChoice BuildChoice() => CanApply ? new(Selection!, IncludeDescendants, IncludeSimilar) : throw new InvalidOperationException("Выбор типа ещё не готов.");
    /// <summary>Позволяет представлению дождаться выполняемого явного выбора перед принятием быстрого двойного щелчка по основной строке.</summary>
    /// <remarks>The owning View awaits this task, then rechecks the captured selection and CanApply;
    /// completion alone does not authorize an obsolete or failed choice.</remarks>
    public Task AwaitSelectionAsync() => relatedTask;
    private void InvalidateSelection() { selectionRevision++; relations.Cancel(); Selection = null; parent = null; relatedReady = false; Children = new([], false); Similar = new([], false); ChildrenOffset = SimilarOffset = 0; Changed(); }
    private void Failed(Exception error) { Status = "Справочник типов недоступен. Выбор не применён."; Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Отменяет и ожидает оба чтения справочника до закрытия собственного окна выбора.</summary>
    public async ValueTask DisposeAsync() { InvalidateSelection(); await directory.DisposeAsync(); await relations.DisposeAsync(); }
}
