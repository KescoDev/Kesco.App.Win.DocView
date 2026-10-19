using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Одно внешнее местоположение с загрузкой по требованию; идентификаторы папок SQL и пути файловой системы различаются.</summary>
public sealed record ExternalContextLocation(LegacyWorkspaceContext Kind, string? Path = null, int Offset = 0, string? Continuation = null);
/// <summary>Видимая исходная строка, никогда не вымышленный архивный документ.</summary>
public sealed record ExternalContextEntry(string Caption, string? DirectoryName = null, AuthorizedFaxFolder? Fax = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ExternalContextEntry);
}
/// <summary>Ограниченная страница папки; фактические возможности файлов, просмотра и изменения принадлежат существующей дочерней функции.</summary>
public sealed record ExternalContextPage(ImmutableArray<ExternalContextEntry> Items, string? ResolvedPath, bool HasMore, string? Continuation = null);

/// <summary>Принадлежащие модели навигация по требованию, возврат и обновление с зафиксированным идентификатором строки без фоновых сохранений и почтовых действий.</summary>
public sealed class ExternalContextProjection : OwnedFeatureViewModel
{
    private readonly Func<ExternalContextLocation, CancellationToken, Task<ExternalContextPage>> read;
    private readonly Func<ExternalContextLocation, ExternalContextEntry?, CancellationToken, Task> open;
    private readonly Stack<ExternalContextLocation> history = [];
    private ExternalContextEntry? selected;
    /// <summary>Создаёт одного независимого владельца местоположения; конструктор не перечисляет SQL или файлы.</summary>
    public ExternalContextProjection(ExternalContextLocation location,
        Func<ExternalContextLocation, CancellationToken, Task<ExternalContextPage>> read,
        Func<ExternalContextLocation, ExternalContextEntry?, CancellationToken, Task> open)
    {
        Validate(location.Kind); Location = location; this.read = read; this.open = open;
    }
    /// <summary>Текущее подтверждённое местоположение, а не запоздалый выбор дерева.</summary>
    public ExternalContextLocation Location { get; private set; }
    /// <summary>Последняя полная разрешённая ограниченная страница; неудачное обновление очищает устаревшие строки до сообщения об ошибке.</summary>
    public ExternalContextPage? Page { get; private set; }
    /// <summary>Независимая текущая исходная строка; устаревшие экземпляры не допускаются.</summary>
    public ExternalContextEntry? Selected
    {
        get => selected;
        set { if (IsBusy || value is not null && Page?.Items.Any(row => ReferenceEquals(row, value)) != true) return; selected = value; Changed(); }
    }
    /// <summary>Предыдущее подтверждённое исходное местоположение доступно.</summary>
    public bool CanBack => !IsBusy && history.Count > 0;
    /// <summary>Текущая исходная страница допускает следующую загрузку по требованию.</summary>
    public bool CanNext => !IsBusy && Page?.HasMore == true;
    /// <summary>Открытие дочернего элемента источника доступно только для текущей строки факса или подтверждённого каталога.</summary>
    public bool CanOpen => !IsBusy && Page is not null && (IsFax(Location.Kind) ? Selected?.Fax is not null : Page.ResolvedPath is not null);
    /// <summary>Можно перейти в выбранный непосредственный дочерний каталог файловой системы без открытия и импорта файлов.</summary>
    public bool CanNavigate => !IsBusy && Page?.ResolvedPath is not null && Selected?.DirectoryName is not null;
    /// <summary>Повторно загружает только текущий источник без сохранения выбора с отозванным доступом.</summary>
    public Task RefreshAsync() => RunAsync(token => LoadAsync(Location, token));
    /// <summary>Переходит на одну ограниченную следующую страницу; ошибка никогда не меняет подтверждённое местоположение.</summary>
    public Task NextAsync()
    {
        if (!CanNext) return Task.CompletedTask;
        var next = Location with { Offset = checked(Location.Offset + 100), Continuation = Page!.Continuation };
        return RunAsync(token => LoadAsync(next, token));
    }
    /// <summary>Восстанавливает подтверждённое местоположение свежим чтением поставщика, включая проверку отзыва прав.</summary>
    public Task BackAsync()
    {
        if (!CanBack) return Task.CompletedTask;
        var previous = history.Peek();
        return RunAsync(async token => { await LoadAsync(previous, token); history.Pop(); Changed(); });
    }
    /// <summary>Фиксирует одну текущую дочернюю строку и корень, отклоняя произвольные пути и чрезмерную глубину навигации.</summary>
    public Task NavigateAsync()
    {
        if (!CanNavigate) return Task.CompletedTask;
        if (history.Count >= 128) { Status = "Превышена глубина папок."; Changed(); return Task.CompletedTask; }
        var current = Location;
        string path = ExternalFolderCatalog.WithinRoot(Page!.ResolvedPath!, Selected!.DirectoryName!);
        return RunAsync(async token => { await LoadAsync(new(current.Kind, path), token); history.Push(current); Changed(); });
    }
    /// <summary>Запускает только существующую дочернюю функцию с владельцем из неизменяемого текущего снимка источника.</summary>
    public Task OpenAsync()
    {
        if (!CanOpen) return Task.CompletedTask;
        var current = Location with { Path = Page!.ResolvedPath ?? Location.Path }; var entry = Selected;
        return RunAsync(token => open(current, entry, token));
    }
    private async Task LoadAsync(ExternalContextLocation next, CancellationToken token)
    {
        Page = null; selected = null; Changed();
        var page = await read(next, token);
        token.ThrowIfCancellationRequested();
        if (page.Items.IsDefault || page.Items.Length > 100 || page.Items.Any(row => string.IsNullOrWhiteSpace(row.Caption)) ||
            IsFax(next.Kind) && page.Items.Any(row => row.Fax is null || row.Fax.Direction != (next.Kind == LegacyWorkspaceContext.FaxIn ? FaxDirection.Incoming : FaxDirection.Outgoing)) ||
            !IsFax(next.Kind) && (page.ResolvedPath is null || page.Items.Any(row => row.DirectoryName is null)))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        Location = next with { Path = page.ResolvedPath ?? next.Path }; Page = page;
        Status = "Папки: " + page.Items.Length + "."; Changed();
    }
    private static bool IsFax(LegacyWorkspaceContext kind) => kind is LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut;
    private static void Validate(LegacyWorkspaceContext kind)
    { if (kind is not (LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut or LegacyWorkspaceContext.Scaner or LegacyWorkspaceContext.SystemFolder)) throw new DeliveryRefusalException(DeliveryIssue.Invalid); }
}
