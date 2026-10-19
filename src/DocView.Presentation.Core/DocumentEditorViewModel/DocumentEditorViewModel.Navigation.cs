using System.Collections.Immutable;
using System.Globalization;

namespace DocView.Presentation.Core;

/// <summary>Window-local page navigation; these choices never change the shared content/history or source indices.</summary>
public enum EditorPageNavigation
{
    /// <summary>First included page in current logical order.</summary>
    First,
    /// <summary>Previous included neighbour, skipping excluded rows.</summary>
    Previous,
    /// <summary>Next included neighbour, skipping excluded rows.</summary>
    Next,
    /// <summary>Last included page in current logical order.</summary>
    Last
}

/// <summary>Portable observed navigation and bounded one-based input for the legacy editor toolbar.</summary>
public sealed partial class DocumentEditorViewModel
{
    private string? pageNumberInput;
    /// <summary>Included output count; excluded restore rows remain in Pages but have no navigation ordinal.</summary>
    public int IncludedPageCount => projection?.Included.Length ?? 0;
    /// <summary>One-based current included ordinal, or zero for an empty/unselected/excluded state.</summary>
    public int CurrentPageNumber => ActiveIncludedIndex is var index && index >= 0 ? index + 1 : 0;
    /// <summary>Editable bounded page-number text, independent of actual selection until the Go command confirms it.</summary>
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
    /// <summary>Observed First/Previous/Next/Last selection action; pass EditorPageNavigation as the command parameter.</summary>
    public AsyncUiCommand NavigateCommand { get; private set; } = null!;
    /// <summary>Confirms the latest PageNumber text without coercing invalid input to another page.</summary>
    public AsyncUiCommand GoToPageCommand { get; private set; } = null!;

    private bool CanNavigate => !IsClosed && !resolving && !running && !projecting && !IsCommandRunning && IncludedPageCount > 0;
    /// <summary>Binary lookup into the shared immutable current-order index, rather than a scan of every page.</summary>
    private int ActiveIncludedIndex => activePage is { } id && projection is { } index && index.Indices.TryGetValue(id, out int position)
        ? index.IncludedIndices.BinarySearch(position) : -1;
    /// <summary>Registers nonmutating commands with the same cancellation/error/disposal ownership as physical actions.</summary>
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
    /// <summary>Creates an observed immediate UI action; it never posts arbitrary callbacks into the Domain operation queue.</summary>
    private AsyncUiCommand LocalCommand(Predicate<object?> available, Predicate<object?> valid, Action<object?> action)
    {
        var command = new AsyncUiCommand((parameter, token) =>
        { token.ThrowIfCancellationRequested(); action(parameter); return Task.CompletedTask; }, logger,
            parameter => available(parameter) && valid(parameter),
            () => { status = "Не удалось выполнить действие просмотра."; Changed(); });
        command.PropertyChanged += CommandChanged; commands.Add(command); return command;
    }
    /// <summary>Preserves nearest-neighbour semantics even when a restore row, rather than an included page, is selected.</summary>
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
    /// <summary>Applies an already-validated local selection inside its own command; old viewport work is cancelled by state events.</summary>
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
