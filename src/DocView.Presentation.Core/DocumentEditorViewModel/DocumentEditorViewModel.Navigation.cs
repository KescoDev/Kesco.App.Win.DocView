using System.Collections.Immutable;
using System.Globalization;

namespace DocView.Presentation.Core;

/// <summary>Локальная навигация страниц окна; не меняет общее содержимое, историю и исходные индексы.</summary>
public enum EditorPageNavigation
{
    /// <summary>Первая включённая страница в текущем логическом порядке.</summary>
    First,
    /// <summary>Предыдущая включённая соседняя страница с пропуском исключённых строк.</summary>
    Previous,
    /// <summary>Следующая включённая соседняя страница с пропуском исключённых строк.</summary>
    Next,
    /// <summary>Последняя включённая страница в текущем логическом порядке.</summary>
    Last
}

/// <summary>Независимые от среды наблюдаемая навигация и ограниченный ввод с отсчётом от единицы для исходной панели редактора.</summary>
public sealed partial class DocumentEditorViewModel
{
    private string? pageNumberInput;
    /// <summary>Число включённых страниц вывода; исключённые строки восстановления остаются в Pages, но не имеют номера навигации.</summary>
    public int IncludedPageCount => projection?.Included.Length ?? 0;
    /// <summary>Текущий номер включённой страницы с единицы либо ноль для пустого, невыбранного или исключённого состояния.</summary>
    public int CurrentPageNumber => ActiveIncludedIndex is var index && index >= 0 ? index + 1 : 0;
    /// <summary>Редактируемый ограниченный текст номера страницы, независимый от фактического выбора до подтверждения командой перехода.</summary>
    public string PageNumber
    {
        get => pageNumberInput ?? (CurrentPageNumber == 0 ? "" : CurrentPageNumber.ToString(CultureInfo.InvariantCulture));
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length > 12) throw new ArgumentException("Page number input exceeds limit.", nameof(value));
            if (IsClosed || resolving || IsCommandRunning || pageNumberInput == value) return;
            pageNumberInput = value; Changed();
        }
    }
    /// <summary>Наблюдаемое действие выбора первой, предыдущей, следующей или последней страницы; параметром команды передаётся EditorPageNavigation.</summary>
    public AsyncUiCommand NavigateCommand { get; private set; } = null!;
    /// <summary>Подтверждает последний текст PageNumber без подмены недопустимого ввода другой страницей.</summary>
    public AsyncUiCommand GoToPageCommand { get; private set; } = null!;

    private bool CanNavigate => !IsClosed && !resolving && !running && !projecting && !IsCommandRunning && IncludedPageCount > 0;
    /// <summary>Двоичный поиск в общем неизменяемом индексе текущего порядка вместо просмотра всех страниц.</summary>
    private int ActiveIncludedIndex => activePage is { } id && projection is { } index && index.Indices.TryGetValue(id, out int position)
        ? index.IncludedIndices.BinarySearch(position) : -1;
    /// <summary>Регистрирует неизменяющие команды с тем же владением отменой, ошибками и освобождением, что и физические действия.</summary>
    private void InitializeNavigationCommands()
    {
        NavigateCommand = LocalCommand(_ => CanNavigate,
            parameter => parameter is EditorPageNavigation direction && Enum.IsDefined(direction) && NavigationIndex(direction) >= 0,
            parameter => NavigateTo(NavigationIndex((EditorPageNavigation)parameter!)));
        GoToPageCommand = LocalCommand(_ => CanNavigate, _ => true, _ =>
        {
            if (!int.TryParse(PageNumber, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ||
                number < 1 || number > IncludedPageCount)
            { status = "Введите номер существующей страницы."; Changed(); return; }
            NavigateTo(number - 1);
        });
    }
    /// <summary>Создаёт наблюдаемое немедленное действие интерфейса; не отправляет произвольные обратные вызовы в очередь операций Domain.</summary>
    private AsyncUiCommand LocalCommand(Predicate<object?> available, Predicate<object?> valid, Action<object?> action)
    {
        var command = new AsyncUiCommand((parameter, token) =>
        { token.ThrowIfCancellationRequested(); action(parameter); return Task.CompletedTask; }, logger,
            parameter => available(parameter) && valid(parameter),
            () => { status = "Не удалось выполнить действие просмотра."; Changed(); });
        command.PropertyChanged += CommandChanged; commands.Add(command); return command;
    }
    /// <summary>Сохраняет выбор ближайшего соседа, даже если выбрана строка восстановления, а не включённая страница.</summary>
    private int NavigationIndex(EditorPageNavigation direction)
    {
        if (projection is not { } index || index.Included.IsEmpty) return -1;
        int found = ActiveIncludedIndex;
        int target = direction switch
        {
            EditorPageNavigation.First => 0,
            EditorPageNavigation.Last => index.Included.Length - 1,
            EditorPageNavigation.Previous => found >= 0 ? found - 1 : activePage is null ? -1 : ~found - 1,
            EditorPageNavigation.Next => found >= 0 ? found + 1 : activePage is null ? 0 : ~found,
            _ => -1
        };
        return target >= 0 && target < index.Included.Length ? target : -1;
    }
    /// <summary>Применяет уже проверенный локальный выбор внутри собственной команды; прежняя работа области просмотра отменяется событиями состояния.</summary>
    private void NavigateTo(int includedIndex)
    {
        if (projection is not { } current || includedIndex < 0 || includedIndex >= current.Included.Length) return;
        Guid target = current.Included[includedIndex];
        if (activePage != target) { selectedAnnotation = null; InvalidateRenderedPage(); }
        var previous = activePage;
        activePage = target; selection.Clear(); selection.Add(target); pageNumberInput = null;
        DisplaySelectionChanged(previous, activePage);
        status = IsDirty ? "Есть несохранённые изменения изображения." : "Изображение не изменено."; Changed();
    }
}
