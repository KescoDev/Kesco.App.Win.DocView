using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Display-only message facts supplied by the owning main/child workflow, separately from read/write authorization.</summary>
public sealed partial class MessageViewModel
{
    private int? displayActor, observedOffset;
    private DocumentReadContext? displayContext;
    private DocumentImageMetadata? displayImage;
    private IReadOnlyList<DocumentMessage>? displayedRowsSource;

    /// <summary>Current bounded readonly rows with platform-neutral tones; original Items and paging contracts remain unchanged.</summary>
    public IReadOnlyList<DocumentMessageDisplayRow> DisplayItems { get; private set; } = [];

    /// <summary>Publishes already-authorized actor/current-image facts; it performs no I/O and cannot manufacture selection authority.</summary>
    /// <remarks>Called on the owning presentation context by ArchiveShell/DocumentWindowViewModel.
    /// Exact context and document equality are checked again when formatting. Missing image/electronic facts stay neutral.
    /// Callers do not substitute a selected workspace owner for the actual principal.</remarks>
    public void SetDisplayContext(int? actorId, DocumentReadContext? context, DocumentImageMetadata? image)
    {
        if (disposed || displayActor == actorId && displayContext == context && displayImage == image) return;
        displayActor = actorId; displayContext = context; displayImage = image;
        displayedRowsSource = null; Changed();
    }

    /// <summary>Rebuilds at most the bounded page after row/context changes; merely repeats notifications without allocations otherwise.</summary>
    private void UpdateDisplayRows()
    {
        if (ReferenceEquals(displayedRowsSource, Items)) return;
        displayedRowsSource = Items;
        bool matches = folder is not null && folder == displayContext && displayImage?.DocumentId == documentId;
        MessageDisplayTone Tone(DocumentMessage message) => MessageDisplay.Tone(message,
            matches ? displayActor : null, matches ? displayImage?.SavedAt : null, observedOffset);
        if (DisplayItems.Count == Items.Count && DisplayItems.Select(row => row.Message).SequenceEqual(Items))
        {
            foreach (var row in DisplayItems) row.SetTone(Tone(row.Message));
            return;
        }
        DisplayItems = Items.Select(message => new DocumentMessageDisplayRow(message,
            Tone(message))).ToArray();
    }
}
