using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Точный заимствованный источник и отдельный рецепт вывода выбранных страниц для открытия окна сохранения.</summary>
/// <remarks>Capturing this value performs no output, IO or mutation. The registry reserves the existing owner
/// only when preparation runs; missing or changed drafts must fail, never reopen or substitute another graph.
/// No lease is transferred to Presentation. Private source metadata must not be formatted into diagnostics.</remarks>
public sealed record EditorArchiveSaveIntent(EditingDocumentSaveSource Source, DocumentSaveSelection Selection)
{
    /// <summary>Проверяет конечную форму идентификатора и геометрии фиксации без утверждения текущих полномочий источника или сервера.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Source); ArgumentNullException.ThrowIfNull(Selection); Selection.Validate();
        if (Source.DraftId == Guid.Empty || Source.GraphRevision < 0 || Source.Baseline is not { Origin: not null, Image: not null, Properties: not null } baseline ||
            baseline.Image.ImageId <= 0 || baseline.Image.DocumentId <= 0 || baseline.Properties.ActorId <= 0 ||
            baseline.Properties.DocumentId != baseline.Image.DocumentId || !Selection.ClientPageIndices.IsEmpty)
            throw new ArgumentException("Invalid editing save capture.");
    }

    /// <summary>Исключает частные метаданные источника из случайной диагностики записи.</summary>
    public override string ToString() => nameof(EditorArchiveSaveIntent);
}
