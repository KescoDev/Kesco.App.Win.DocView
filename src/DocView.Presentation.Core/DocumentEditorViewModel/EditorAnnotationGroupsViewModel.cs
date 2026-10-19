using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Local visibility choice bound to the original page/revision, including asynchronous dialog closure.</summary>
public sealed record EditorAnnotationViewIntent(Guid? Page, long Revision, EditingAnnotationView View);

/// <summary>One detached visible-author label choice; captions are document metadata and never logged.</summary>
public sealed class EditorAnnotationGroupChoice(string group, bool selected) : INotifyPropertyChanged
{
    private bool selected = selected;
    /// <summary>Exact ordinal nonempty source label, without trimming or case normalization.</summary>
    public string Group { get; } = group;
    /// <summary>Local checkbox only; changing it does not delete, save or authorize a mark.</summary>
    public bool Selected { get => selected; set { if (selected == value) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Portable all/hidden/current-author/checked-group dialog state for one editor view.</summary>
/// <remarks>Owns local filter choices and one finite authenticated-author read; borrowed editor owns no
/// new history/pixels here. One observed load resolves the authenticated author and complete metadata-only
/// document catalog; no partial list is exposed as complete. The View owns disposal and actual dialog closure.</remarks>
public sealed class EditorAnnotationGroupsViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentEditorViewModel editor;
    private readonly long revision;
    private readonly Guid? page;
    private EditingAnnotationViewMode mode;
    private EditingAnnotationAuthor? author;
    private bool completed, disposed, catalogComplete;
    private string error = "";
    private IReadOnlyList<EditorAnnotationGroupChoice> rows = [];
    /// <summary>Captures page/revision and view preferences; native group metadata loads only when the dialog opens.</summary>
    public EditorAnnotationGroupsViewModel(DocumentEditorViewModel editor, IEditingAnnotationAuthorReader authors, ILogger<EditorAnnotationGroupsViewModel> logger)
    {
        this.editor = editor ?? throw new ArgumentNullException(nameof(editor)); ArgumentNullException.ThrowIfNull(authors);
        revision = editor.State?.Graph.Revision ?? throw new InvalidOperationException("Editor groups are unavailable."); page = editor.ActivePage?.Id;
        var view = editor.AnnotationView; mode = view.Mode;
        LoadCommand = new(async (_, token) =>
        {
            error = ""; author = null; using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
            try
            {
                using (var authorDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                using (var authorToken = CancellationTokenSource.CreateLinkedTokenSource(linked.Token, authorDeadline.Token))
                {
                    try
                    {
                        var result = await authors.ReadCurrentAnnotationAuthorAsync(authorToken.Token);
                        if (!disposed && IsCurrent && result is { EmployeeId: > 0 } && (result.Group is null || result.Group.Length <= DocumentEditingState.MaximumAnnotationLabelCharacters) && result.Group?.Contains('\0') != true)
                            author = result;
                        else if (!disposed) error = "Текущего автора заметок определить не удалось.";
                    }
                    catch (OperationCanceledException) when (!linked.IsCancellationRequested) { error = "Превышено время чтения текущего автора."; }
                    catch (Exception failure) when (failure is not OperationCanceledException)
                    { error = "Текущего автора заметок определить не удалось."; logger.LogWarning("Annotation author lookup failed with {ExceptionType}", failure.GetType().Name); }
                }
                linked.Token.ThrowIfCancellationRequested();
                if (disposed || !IsCurrent) return;
                var groups = await editor.ReadAnnotationGroupsAsync(revision, linked.Token);
                if (disposed || !IsCurrent) return;
                foreach (var row in rows) row.PropertyChanged -= Changed;
                rows = groups.OrderBy(value => value, StringComparer.CurrentCulture)
                    .Select(value => new EditorAnnotationGroupChoice(value, view.Mode == EditingAnnotationViewMode.All ||
                        view.Mode == EditingAnnotationViewMode.CurrentGroup && value == view.CurrentGroup || view.Groups?.Contains(value) == true)).ToArray();
                foreach (var row in rows) row.PropertyChanged += Changed;
                catalogComplete = true;
            }
            finally { if (linked.IsCancellationRequested && !disposed) error = "Чтение групп заметок отменено."; Changed(); }
        }, logger, _ => !disposed && !completed && IsCurrent && !catalogComplete, () => { error = "Не удалось прочитать полный список групп заметок."; Changed(); });
        LoadCommand.PropertyChanged += Changed; editor.PropertyChanged += Changed;
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Complete metadata-only rows for the captured document, including recoverable pages; never a partial success.</summary>
    public IReadOnlyList<EditorAnnotationGroupChoice> Groups => !disposed && !completed && IsCurrent && catalogComplete ? rows : [];
    /// <summary>Local filter mode, unrelated to persisted output intent or edit rights.</summary>
    public EditingAnnotationViewMode Mode
    {
        get => mode;
        set { if (!Enum.IsDefined(value)) throw new ArgumentException("Invalid group mode."); if (disposed || completed) return; mode = value; Changed(); }
    }
    /// <summary>Observed finite author/full-catalog read; missing identity never borrows a UI-selected employee.</summary>
    public AsyncUiCommand LoadCommand { get; }
    private bool IsCurrent => editor.IsRevisionCurrent(revision) && editor.ActivePage?.Id == page;
    /// <summary>Only the reviewed scope and a known actor for Own mode can be confirmed.</summary>
    public bool CanConfirm => !disposed && !completed && IsCurrent && (mode != EditingAnnotationViewMode.CurrentGroup || author is not null) &&
        (mode != EditingAnnotationViewMode.SelectedGroups || catalogComplete);
    /// <summary>Safe validation/error text without group labels or reader exception messages.</summary>
    public string Status => !IsCurrent ? "Страница или права изменились. Откройте диалог заново." : error.Length > 0 ? error :
        LoadCommand.IsRunning ? "Читаются группы заметок документа…" :
        mode == EditingAnnotationViewMode.CurrentGroup && author is null ? "Текущий автор заметок недоступен." : "";
    /// <summary>Returns a local visibility intent without modifying graph/output; the surface applies only after actual closure.</summary>
    public bool TryAccept(out EditorAnnotationViewIntent? result)
    {
        result = null; if (!CanConfirm) return false;
        var view = new EditingAnnotationView(mode, author?.Group, rows.Where(value => value.Selected).Select(value => value.Group).ToImmutableHashSet(StringComparer.Ordinal));
        try { view.Validate(); }
        catch (ArgumentException) { error = "Выбранные группы превышают допустимый размер фильтра."; Changed(); return false; }
        result = new(page, revision, view); completed = true; Changed(); return true;
    }
    private void Changed(object? sender = null, PropertyChangedEventArgs? args = null)
    { if (!disposed) PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Cancels/joins the owned author read and releases every borrowed editor/row listener before the View completes closure.</summary>
    public async ValueTask DisposeAsync()
    {
        if (disposed) return; disposed = true; editor.PropertyChanged -= Changed;
        LoadCommand.PropertyChanged -= Changed; foreach (var row in rows) row.PropertyChanged -= Changed;
        await LoadCommand.DisposeAsync(); author = null; rows = [];
    }
}
