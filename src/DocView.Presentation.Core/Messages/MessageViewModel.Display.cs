using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Сведения сообщения только для отображения от процесса главного или дочернего окна владельца, отдельно от разрешения чтения и записи.</summary>
public sealed partial class MessageViewModel
{
    private int? displayActor, observedOffset;
    private DocumentReadContext? displayContext;
    private DocumentImageMetadata? displayImage;
    private IReadOnlyList<DocumentMessage>? displayedRowsSource;

    /// <summary>Текущие ограниченные строки только для чтения с независимыми цветовыми состояниями; исходные договорённости Items и перелистывания сохраняются.</summary>
    public IReadOnlyList<DocumentMessageDisplayRow> DisplayItems { get; private set; } = [];

    /// <summary>Публикует уже разрешённые сведения о действующем лице и текущем изображении; не выполняет ввод-вывод и не создаёт полномочий выбора.</summary>
    /// <remarks>Called on the owning presentation context by ArchiveShell/DocumentWindowViewModel.
    /// Exact context and document equality are checked again when formatting. Missing image/electronic facts stay neutral.
    /// Callers do not substitute a selected workspace owner for the actual principal.</remarks>
    public void SetDisplayContext(int? actorId, DocumentReadContext? context, DocumentImageMetadata? image)
    {
        if (disposed || displayActor == actorId && displayContext == context && displayImage == image) return;
        displayActor = actorId; displayContext = context; displayImage = image;
        displayedRowsSource = null; Changed();
    }

    /// <summary>Перестраивает не более ограниченной страницы после смены строк или контекста; иначе лишь повторяет уведомления без выделений памяти.</summary>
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
