using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <summary>Проверяет цели повторной формы по фактическому прежнему содержимому, истории и неизменным зарезервированным данным.</summary>
    private DocumentSaveIssue ReviewPrintedReplacement(StandSaveCatalog state, DocumentSaveRequest request, int form)
    {
        if (Volatile.Read(ref editingRegistry) is null) return DocumentSaveIssue.CapabilityUnavailable;
        int target = request.Intent.DocumentId!.Value;
        var document = state.Documents.Single(value => value.Metadata.DocumentId == target);
        var facts = StandSaveCatalogRepository.Facts(state, document);
        if (DocumentPrintedFormReplacementRules.Review(facts, form) != DocumentArchiveMutationIssue.None)
            return DocumentSaveIssue.Denied;
        var removed = state.Images.Where(value => value.Metadata.DocumentId == target && value.Metadata.PrintedFormId == form).ToArray();
        if (state.Faxes.Any(value => removed.Any(image => image.Metadata.ImageId == value.ImageId))) return DocumentSaveIssue.Denied;
        if (state.Operations.Any(value => value.OperationId != request.OperationId && value.Identities.DocumentId == target &&
            value.Phase != StandCatalogSavePhase.Finalized) || state.PrintedReplacements.Length >= StandSaveCatalogRepository.MaximumOperations)
            return DocumentSaveIssue.Busy;
        foreach (var image in removed)
            if (!state.Operations.Any(value => value.OperationId == image.OperationId && value.Phase == StandCatalogSavePhase.Finalized))
                return DocumentSaveIssue.Conflict;
        var operation = state.Operations.SingleOrDefault(value => value.OperationId == request.OperationId);
        if (operation is not null && (operation.PrintedReplacement is not { } capture || capture.MainImageId != document.MainImageId ||
            !capture.Images.SequenceEqual(state.Images.Where(value => value.Metadata.DocumentId == target))))
            return DocumentSaveIssue.Conflict;
        return DocumentSaveIssue.None;
    }
}
