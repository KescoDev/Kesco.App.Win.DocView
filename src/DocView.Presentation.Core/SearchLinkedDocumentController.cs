using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Resolves the linked-search anchor caption through an authorized read-only ID query.</summary>
/// <remarks>The source editor owns this controller. One latest slot rejects a late name after the user types or
/// chooses another document. Provider deadlines/cancellation apply; no Found, work, read-mark or link write occurs.</remarks>
public sealed class SearchLinkedDocumentController : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly SearchResultsBrowser browser;
    private readonly int employeeId;
    private readonly LatestOperation name = new();
    /// <summary>Detached source criterion, never applied on close/cancel.</summary>
    public SearchLinkedDocumentDraft Draft { get; }
    /// <summary>Resolved name or preserved source identity.</summary>
    public string Caption { get; private set; }
    /// <summary>Safe optional resolution failure, independent of validation.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Captures the actual operator; persistence independently verifies its SID association.</summary>
    public SearchLinkedDocumentController(SearchEditorOption option, SearchResultsBrowser browser, int employeeId)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId); this.browser = browser; this.employeeId = employeeId; Draft = new(option); Caption = Draft.Caption; }
    /// <summary>Reads only this anchor's metadata, without altering the XML ID or creating an unrestricted search.</summary>
    public Task LoadNameAsync()
    {
        if (Draft.Id is not { } id) return Task.CompletedTask;
        var context = new AdHocQueryDocumentContext(employeeId, new([new DocumentIdsCriterion([id])], FoundSearchMode.Replace));
        return name.RunAsync(ct => browser.DetailsAsync(context, id, ct), details =>
        { Caption = details is null ? Draft.Caption : SearchLinkedDocumentDraft.CaptionFor(details); Status = details is null ? "Исходный документ недоступен. Код сохранён." : ""; Changed(); },
            _ => { Status = "Не удалось прочитать название документа. Код сохранён."; Changed(); }, _ => { });
    }
    /// <summary>Typing changes only the next nested-search text, not the selected anchor; invalidates a pending name read.</summary>
    public void CancelName() => name.Cancel();
    /// <summary>Publishes one explicitly chosen card and invalidates the old caption request.</summary>
    public void Choose(DocumentDetails details) { name.Cancel(); Draft.Choose(details); Caption = Draft.Caption; Status = ""; Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => name.DisposeAsync();
}
