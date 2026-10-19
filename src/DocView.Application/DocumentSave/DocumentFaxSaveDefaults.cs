using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходные лица факса из AddDB, добавляемые после инициализации шаблона без изменения пользовательских реквизитов.</summary>
/// <remarks>Acquisition composition uses this once when initializing a common save review. Sender then
/// recipient are added by identity, preserving existing template/user order and ignoring unknown zero IDs.
/// PersonBlock.AddPerson is the legacy reference; direct defaults do not execute UsedPersons writes.
/// This operation performs no IO, date-validity lookup, permission check or save authorization. Subsequent
/// user edits/type refresh must not reapply acquisition defaults or substitute transfer time for document date.</remarks>
public static class DocumentFaxSaveDefaults
{
    /// <summary>Возвращает отделённый черновик с однократно добавленными известными лицами факса; остальные значения неизменны.</summary>
    public static DocumentPropertyDraft Apply(DocumentFaxSaveCapture capture, DocumentPropertyDraft input)
    {
        ArgumentNullException.ThrowIfNull(capture); ArgumentNullException.ThrowIfNull(capture.Facts);
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(input.Values);
        capture.Facts.Validate();
        if (capture.CaptureId == Guid.Empty || capture.Facts.AssociatedImageId is not null ||
            capture.Facts.TransferEndedAt is null || capture.Facts.TransferEndedAt == DateTime.MinValue ||
            input.EditablePersonIds.IsDefault || input.EditablePersonIds.Length > 1024 ||
            input.EditablePersonIds.Any(id => id <= 0) || input.EditablePersonIds.Distinct().Count() != input.EditablePersonIds.Length)
            throw new ArgumentException("A valid unassociated capture and bounded distinct person choices are required.");
        var people = input.EditablePersonIds;
        foreach (int id in new[] { capture.Facts.SenderPersonId, capture.Facts.RecipientPersonId })
        {
            if (id == 0 || people.Contains(id)) continue;
            if (people.Length == 1024) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            people = people.Add(id);
        }
        return input with { EditablePersonIds = people };
    }
}
