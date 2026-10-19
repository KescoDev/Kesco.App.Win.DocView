using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Неизменяемые метаданные редактора, зафиксированные до любого await проверки полномочий действующего лица или источника.</summary>
/// <remarks>Bound to the exact view/draft/key/revision and window-local selected stable IDs.
/// This grants no source authority or preparation; fresh baseline and sole-consumer checks remain required.</remarks>
public sealed class EditorArchiveCopyCapture
{
    internal EditorArchiveCopyCapture(DocumentEditorViewModel owner, Guid draftId, DocumentEditingOwnerKey key,
        long revision, ImmutableArray<Guid> selectedPages, bool selectedOnly)
    { Owner = owner; DraftId = draftId; Key = key; Revision = revision; SelectedPageIds = selectedPages; SelectedOnly = selectedOnly; }
    internal DocumentEditorViewModel Owner { get; }
    /// <summary>Точный зарегистрированный идентификатор общего черновика, независимый от совпадающих числовых архивных идентификаторов.</summary>
    public Guid DraftId { get; }
    /// <summary>Исходное происхождение источника и версия изображения для новой проверки полномочий.</summary>
    public DocumentEditingOwnerKey Key { get; }
    /// <summary>Версия графа, синхронно подтверждённая вызывающим вывод редактора.</summary>
    public long Revision { get; }
    /// <summary>Собственная неизменяемая копия исходного локального выбора, а не заимствованный изменяемый набор.</summary>
    public ImmutableArray<Guid> SelectedPageIds { get; }
    /// <summary>Исходный выбор всех или выбранных страниц; последующий выбор его не меняет.</summary>
    public bool SelectedOnly { get; }
}

public sealed partial class DocumentEditorViewModel
{
    /// <summary>Синхронно фиксирует точные метаданные редактора в последовательном контексте представления.</summary>
    /// <remarks>The original Copy API is also used by native new-document Save to preserve the
    /// same owner/revision/selection invariant. It creates no Copy or Save business request.</remarks>
    public EditorArchiveCopyCapture CaptureArchiveCopy(bool selectedOnly)
    {
        if (!CanEdit || ArchiveKey is not { } key || State is not { } current || !IsRevisionCurrent(current.Graph.Revision))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var selected = current.Graph.Pages.Where(page => selection.Contains(page.Id)).Select(page => page.Id).ToImmutableArray();
        if (selectedOnly && !current.Graph.Pages.Any(page => page.IsIncluded && selection.Contains(page.Id)))
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        return new(this, view.DraftOwner.DraftId, key, current.Graph.Revision, selected, selectedOnly);
    }

    /// <summary>После новых чтений отклоняет изменение владельца, ключа, версии и выбора вместо повторной фиксации.</summary>
    /// <remarks>The check and existing capture are synchronous; no dispatcher pumping or await separates them.
    /// Preparation still submits the resulting original revision to its one shared owner consumer.</remarks>
    public EditorArchiveSaveIntent CaptureArchiveSave(DocumentEditingAccess baseline, EditorArchiveCopyCapture expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (!ReferenceEquals(expected.Owner, this) || view.DraftOwner.DraftId != expected.DraftId || ArchiveKey != expected.Key ||
            !CanEdit || !IsRevisionCurrent(expected.Revision) || !selection.SetEquals(expected.SelectedPageIds))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        return CaptureArchiveSave(baseline, expected.SelectedOnly);
    }

    /// <summary>Определяет уже зафиксированный фрагмент или выбор SavePart после новой проверки полномочий без принятия нового графа.</summary>
    public EditorArchiveSaveIntent CaptureArchiveSelection(DocumentEditingAccess baseline, EditorArchiveCopyCapture expected,
        DocumentSaveSelection chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        _ = CaptureArchiveSave(baseline, expected);
        if (chosen.Format != State!.Graph.Format || !chosen.ClientPageIndices.IsEmpty || chosen.EditingPages.IsEmpty)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        if (chosen.Fragment is { } bounds)
        {
            if (chosen.EditingPages.Length != 1 || chosen.RetainPageRemainder)
                throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            return CaptureArchiveSave(baseline, false, new(chosen.EditingPages[0], expected.Revision, bounds));
        }
        return CaptureArchiveSubset(baseline, expected.Revision, chosen);
    }

    /// <summary>Читает свежие полномочия вывода для точного состояния редактора, зафиксированного до первого await.</summary>
    /// <remarks>Mail, print and download composition use this metadata-only bridge. The continuation
    /// keeps the caller's serialized presentation context; it never recaptures a newer shared draft
    /// or changed local selection. Owned preparation still rechecks the captured revision.</remarks>
    public async Task<EditorArchiveSaveIntent> CaptureArchiveOutputAsync(DocumentEditingAccessService access,
        bool selectedOnly, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(access);
        token.ThrowIfCancellationRequested();
        var expected = CaptureArchiveCopy(selectedOnly);
        var current = await access.ReadAsync(expected.Key.Origin, expected.Key.Image, token);
        token.ThrowIfCancellationRequested();
        if (current.Availability != DocumentEditingAvailability.Available || current.Access is not { } baseline)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        return CaptureArchiveSave(baseline, expected);
    }

    /// <summary>Фиксирует постоянное подмножество выбора страниц, только пока опубликована точная версия его редактора.</summary>
    /// <remarks>The desktop SavePart workflow calls this after the owned chooser closes. Page numbers
    /// were resolved by the chooser; this method never interprets them against a later reordered graph.</remarks>
    public EditorArchiveSaveIntent CaptureArchiveSubset(DocumentEditingAccess baseline, long sourceRevision,
        DocumentSaveSelection chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        var capture = CaptureArchiveSave(baseline, selectedOnly: false);
        if (capture.Source.GraphRevision != sourceRevision || !chosen.RetainPageRemainder || chosen.Fragment is not null ||
            !chosen.ClientPageIndices.IsEmpty || chosen.EditingPages.IsEmpty)
            throw new InvalidOperationException("The selected page capture is no longer current.");
        var split = DocumentSaveGraphPolicy.CaptureSplit(State!.Graph, chosen);
        if (split.Remainder is null) throw new ArgumentException("Choose a proper page subset.");
        var result = capture with { Selection = chosen with { EditingPages = split.Selected.Pages.Select(page => page.Id).ToImmutableArray() } };
        result.Validate(); return result;
    }

    /// <summary>Фиксирует все включённые страницы, выбранные включённые страницы либо точный фрагмент в координатах источника для проверки сохранения.</summary>
    /// <remarks>Composition obtains a fresh Application editing baseline matching this owner's original image.
    /// This synchronous presentation-context capture contains metadata only. Graph-order selection is stable;
    /// a delayed crop from another revision/page is rejected. Actual registry preparation rechecks authority and
    /// revision in its sole consumer. No pixels, file, history, checkpoint or remainder mutation is created.</remarks>
    public EditorArchiveSaveIntent CaptureArchiveSave(DocumentEditingAccess baseline, bool selectedOnly,
        EditorCropIntent? fragment = null, bool retainPageRemainder = false)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        if (!CanEdit || ArchiveKey is not { } key || State is not { } current || view.Subscription.Current is not { IsClosed: false } publication ||
            publication.State.Availability != DocumentEditingAvailability.Available || publication.State.Graph.Revision != current.Graph.Revision ||
            baseline.Origin != key.Origin || baseline.Image != key.Image ||
            baseline.Properties.DocumentId != key.Image.DocumentId)
            throw new InvalidOperationException("Editing source is not available for this capture.");
        ImmutableArray<Guid> ids = [];
        if (fragment is { } crop)
        {
            if (crop.Revision != current.Graph.Revision || ActivePage is not { IsIncluded: true } page ||
                page.Id != crop.Page || !page.Geometry.AllowsCrop(crop.SourceBounds))
                throw new ArgumentException("Stale source fragment.");
            ids = [crop.Page];
        }
        else if (selectedOnly)
        {
            ids = current.Graph.Pages.Where(page => page.IsIncluded && selection.Contains(page.Id)).Select(page => page.Id).ToImmutableArray();
            if (ids.IsEmpty) throw new ArgumentException("No included pages selected.");
        }
        var output = new DocumentSaveSelection(current.Graph.Format, ids, [], Fragment: fragment?.SourceBounds)
        { RetainPageRemainder = retainPageRemainder };
        _ = DocumentSaveGraphPolicy.Capture(current.Graph, output);
        var capture = new EditorArchiveSaveIntent(new(view.DraftOwner.DraftId, current.Graph.Revision, baseline), output);
        capture.Validate(); return capture;
    }
}
