using System.Text.Json;
using DocView.Application;

namespace DocView.Infrastructure;

internal sealed partial class StandSaveCatalogRepository
{
    /// <summary>Проверяет ограниченные исторические одобрения, не считая их командами и успешным завершением.</summary>
    private void ValidateCompletionAttempts(StandSaveCatalog state)
    {
        Bound(state.CompletionAttempts, MaximumOperations);
        if (state.CompletionAttempts.Select(value => value.AttemptId).Distinct().Count() != state.CompletionAttempts.Length ||
            state.CompletionAttempts.GroupBy(value => value.OperationId).Any(group => group.Count() > 8))
            throw new InvalidDataException("Invalid bounded completion attempts.");
        var usedIds = state.Operations.Select(value => value.OperationId).Concat(state.FaxSources.Select(value => value.SourceId))
            .Concat(state.DeletedImages.Select(value => value.OperationId)).Concat(state.Remainders.Select(value => value.RetentionOperationId))
            .Concat(state.Remainders.Select(value => value.First.OperationId))
            .Concat(state.Remainders.Where(value => value.Second is not null).Select(value => value.Second!.OperationId)).ToHashSet();
        foreach (var attempt in state.CompletionAttempts)
        {
            var operation = state.Operations.SingleOrDefault(value => value.OperationId == attempt.OperationId);
            if (attempt.AttemptId == Guid.Empty || usedIds.Contains(attempt.AttemptId) || attempt.ReviewedRevision <= 0 ||
                attempt.ReviewedRevision >= state.Revision || operation is null || !operation.FinalizationStarted ||
                operation.Phase == StandCatalogSavePhase.Reserved || attempt.Completed == operation.Required ||
                (attempt.Completed & ~operation.Completed) != 0 || attempt.Properties is null || attempt.Image is null ||
                attempt.Properties.DocumentId != operation.Identities.DocumentId || attempt.Image.ImageId != operation.Identities.ImageId ||
                attempt.Image.DocumentId != operation.Identities.DocumentId)
                throw new InvalidDataException("Completion attempt lacks actual saved ownership.");
            Property(attempt.Properties); Image(attempt.Image); Bound(attempt.Links, 1024);
            if (attempt.MainImageId is <= 0 || attempt.Links.Length != operation.Links.Length || attempt.Confirmations.IsDefault ||
                attempt.Confirmations.Any(value => value != DocView.Domain.DocumentPropertyIssue.CountryMismatch) ||
                attempt.Confirmations.Distinct().Count() != attempt.Confirmations.Length)
                throw new InvalidDataException("Invalid completion attempt capture.");
            for (int index = 0; index < attempt.Links.Length; index++)
            {
                var link = attempt.Links[index]; var original = operation.Links[index];
                if (link.Target is null || link.Target.DocumentId != original.TargetId || link.Direction != original.Direction || link.FieldId != original.FieldId)
                    throw new InvalidDataException("Completion attempt changed original link identity.");
                Property(link.Target);
            }
        }
    }

    /// <summary>Требует точной неизменной истории и отдельной публикации одобрения без действий относительно фактических полных текущих сведений.</summary>
    private static void PreserveCompletionAttempts(StandSaveCatalog before, StandSaveCatalog after)
    {
        var next = after.CompletionAttempts.ToDictionary(value => value.AttemptId);
        foreach (var old in before.CompletionAttempts)
            if (!next.TryGetValue(old.AttemptId, out var preserved) || JsonSerializer.Serialize(old, Json) != JsonSerializer.Serialize(preserved, Json))
                throw new InvalidDataException("Completion attempt history changed or disappeared.");
        var oldIds = before.CompletionAttempts.Select(value => value.AttemptId).ToHashSet();
        var added = after.CompletionAttempts.Where(value => !oldIds.Contains(value.AttemptId)).ToArray();
        if (added.Length == 0) return;
        if (added.Length != 1) throw new InvalidDataException("Approval requires one explicit attempt.");
        var attempt = added[0];
        var operation = before.Operations.SingleOrDefault(value => value.OperationId == attempt.OperationId);
        var document = before.Documents.SingleOrDefault(value => value.Metadata.DocumentId == operation?.Identities.DocumentId);
        var image = before.Images.SingleOrDefault(value => value.Metadata.ImageId == operation?.Identities.ImageId);
        if (attempt.ReviewedRevision != before.Revision || operation is not { Phase: StandCatalogSavePhase.FileCommitted } ||
            operation.Completed != attempt.Completed || document is null || image is null || image.OperationId != operation.OperationId ||
            !document.Metadata.HasSameRevision(attempt.Properties) || image.Metadata != attempt.Image || document.MainImageId != attempt.MainImageId)
            throw new InvalidDataException("Approval differs from actual current content.");
        for (int index = 0; index < operation.Links.Length; index++)
        {
            var original = operation.Links[index]; var link = attempt.Links[index];
            var target = before.Documents.SingleOrDefault(value => value.Metadata.DocumentId == original.TargetId);
            if (target is null || !target.Metadata.HasSameRevision(link.Target) ||
                before.Links.Contains(StandDocumentSaveBoundary.CompletionPair(operation, original)) != link.AlreadyPresent)
                throw new InvalidDataException("Approval differs from actual current target.");
        }
        var expected = before with
        {
            Revision = after.Revision,
            CompletionAttempts = after.CompletionAttempts,
            Operations = before.Operations.SetItem(before.Operations.IndexOf(operation), operation with { FinalizationStarted = true })
        };
        if (JsonSerializer.Serialize(expected, Json) != JsonSerializer.Serialize(after, Json))
            throw new InvalidDataException("Approval publication includes unreviewed effects.");
    }
}
