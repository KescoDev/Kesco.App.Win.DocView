using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

internal sealed partial class StandSaveCatalogRepository
{
    internal const int MaximumPendingRemainders = 16;

    /// <summary>Проверяет ограниченные исторические данные, не считая старые исходные строки текущими полномочиями перезаписи.</summary>
    private void ValidateRemainders(StandSaveCatalog state)
    {
        Bound(state.Remainders, MaximumOperations);
        if (state.Remainders.Count(x => x.State != DocumentSaveRemainderPersistenceState.Released) > MaximumPendingRemainders)
            throw new InvalidDataException("Too many pending companion files.");
        var identities = new HashSet<Guid>();
        var operations = state.Operations.ToDictionary(x => x.OperationId);
        var deletions = state.DeletedImages.Select(x => x.OperationId).ToHashSet();
        foreach (var value in state.Remainders)
        {
            if (value.First is null || value.Source is null || value.Artifact is null || !Enum.IsDefined(value.State) ||
                value.Source.CatalogId != state.CatalogId || !identities.Add(value.First.OperationId) ||
                !identities.Add(value.RetentionOperationId) || operations.ContainsKey(value.RetentionOperationId) ||
                deletions.Contains(value.First.OperationId) || deletions.Contains(value.RetentionOperationId))
                throw new InvalidDataException("Invalid companion ownership identities.");
            Property(value.Source.Properties); Image(value.Source.Image);
            var record = RemainderRecord(state, value); record.Capture.Validate();
            if (value.First.ArchiveId != state.ArchiveId)
                throw new InvalidDataException("Companion escaped its archive.");
            if (operations.TryGetValue(value.First.OperationId, out var first) &&
                (first.Intent.Mode != value.First.Mode || first.Intent.DocumentId != value.First.TargetDocumentId ||
                 first.Intent.ImageId != value.First.TargetImageId || first.Required != value.First.Required ||
                 first.Stage.Artifact != value.First.Artifact || !SameRemainderSource(first.Source, value.Source)))
                throw new InvalidDataException("First operation differs from companion capture.");
            if (value.Second is { } second)
            {
                if (second.Source is null || second.Source.CatalogId != state.CatalogId ||
                    !identities.Add(second.OperationId) || deletions.Contains(second.OperationId) ||
                    value.State == DocumentSaveRemainderPersistenceState.Intent)
                    throw new InvalidDataException("Invalid companion second barrier.");
                Property(second.Source.Properties); Image(second.Source.Image); record.Second!.Validate(record.Capture);
                if (operations.TryGetValue(second.OperationId, out var replacement) &&
                    (second.PreAdmissionRejection is not null || replacement.Intent.Mode != DocumentSaveMode.ReplaceImage || replacement.Intent.DocumentId != second.Source.Image.DocumentId ||
                     replacement.Intent.ImageId != second.Source.Image.ImageId || replacement.Stage.Artifact != second.Artifact ||
                     replacement.Required != DocumentSaveRequiredSteps.PropertiesAndPersons || !SameRemainderSource(replacement.Source, second.Source)))
                    throw new InvalidDataException("Second operation differs from pinned companion barrier.");
            }
        }
    }

    /// <summary>Сохраняет все неизменные данные и односторонние барьеры очистки и второй отправки при посторонних записях всего каталога.</summary>
    private static void PreserveRemainders(StandSaveCatalog before, StandSaveCatalog after)
    {
        var next = after.Remainders.ToDictionary(x => x.First.OperationId);
        foreach (var old in before.Remainders)
        {
            if (!next.TryGetValue(old.First.OperationId, out var retained) || Capture(old) != Capture(retained) ||
                !Allowed(old.State, retained.State) || old.Second is { } previousSecond &&
                (retained.Second is null || Pin(previousSecond) != Pin(retained.Second) || previousSecond.PreAdmissionRejection is not null &&
                 JsonSerializer.Serialize(previousSecond.PreAdmissionRejection, Json) != JsonSerializer.Serialize(retained.Second.PreAdmissionRejection, Json)) ||
                old.Second is null && retained.Second is not null &&
                (old.State != DocumentSaveRemainderPersistenceState.Sealed || retained.State != old.State || retained.Second.PreAdmissionRejection is not null) ||
                old.Second?.PreAdmissionRejection is null && retained.Second?.PreAdmissionRejection is not null &&
                (old.Second is null || old.State != DocumentSaveRemainderPersistenceState.Sealed || retained.State != old.State))
                throw new InvalidDataException("Companion history changed.");
        }
        var prior = before.Remainders.Select(x => x.First.OperationId).ToHashSet();
        foreach (var added in after.Remainders.Where(x => !prior.Contains(x.First.OperationId)))
        {
            if (added.State != DocumentSaveRemainderPersistenceState.Intent || added.Second is not null)
                throw new InvalidDataException("New companion skipped its intent.");
            if (before.Operations.Any(x => x.OperationId == added.First.OperationId))
                throw new InvalidDataException("Companion intent appeared after first dispatch.");
            CurrentSource(before, added.Source);
        }
        foreach (var pinned in after.Remainders.Where(x => x.Second is not null &&
            before.Remainders.Any(old => old.First.OperationId == x.First.OperationId && old.Second is null)))
        {
            if (before.Operations.Any(x => x.OperationId == pinned.Second!.OperationId))
                throw new InvalidDataException("Companion second pin appeared after dispatch.");
            CurrentSource(before, pinned.Second!.Source);
        }

        static string Capture(StandSavedRemainder value) => JsonSerializer.Serialize(value with
        { State = DocumentSaveRemainderPersistenceState.Intent, Second = null }, Json);
        static string Pin(StandSavedRemainderSecond value) => JsonSerializer.Serialize(value with { PreAdmissionRejection = null }, Json);
        static bool Allowed(DocumentSaveRemainderPersistenceState old, DocumentSaveRemainderPersistenceState next) =>
            old == next || old == DocumentSaveRemainderPersistenceState.Intent && next is
                DocumentSaveRemainderPersistenceState.Sealed or DocumentSaveRemainderPersistenceState.ReleaseRequested ||
            old == DocumentSaveRemainderPersistenceState.Sealed && next == DocumentSaveRemainderPersistenceState.ReleaseRequested ||
            old == DocumentSaveRemainderPersistenceState.ReleaseRequested && next == DocumentSaveRemainderPersistenceState.Released;
    }

    /// <summary>Новые фиксации и закрепления требуют фактических текущих полных сведений источника; существующая история сохраняется при последующих допустимых правках и удалении.</summary>
    private static void CurrentSource(StandSaveCatalog state, StandCatalogSource source)
    {
        var document = state.Documents.SingleOrDefault(x => x.Metadata.DocumentId == source.Properties.DocumentId)?.Metadata;
        var image = state.Images.SingleOrDefault(x => x.Metadata.ImageId == source.Image.ImageId)?.Metadata;
        if (source.CatalogId != state.CatalogId || image != source.Image || document is null ||
            document.AllowedFields != DocumentPropertyFields.All || !document.HasSameRevision(source.Properties))
            throw new InvalidDataException("Companion source is not the current private revision.");
    }

    /// <summary>Сравнивает сериализованные закрытые снимки, поскольку сравнение записей использует ссылочное равенство неизменных массивов.</summary>
    private static bool SameRemainderSource(StandCatalogSource? left, StandCatalogSource right) =>
        left is not null && JsonSerializer.Serialize(left, Json) == JsonSerializer.Serialize(right, Json);

    /// <summary>Сопоставляет проверенные плоские метаданные данным приложения только для наблюдения без создания повторного запроса.</summary>
    internal static DocumentSaveRemainderPersistenceRecord RemainderRecord(StandSaveCatalog state, StandSavedRemainder value)
    {
        var origin = new SimulatorDocumentContext(state.CatalogId, state.ActorId);
        var source = new EditingDocumentSaveSource(value.DraftId, value.GraphRevision,
            new(origin, value.Source.Image, value.Source.Properties));
        var capture = new DocumentSaveRemainderPersistenceCapture(value.RetentionOperationId, value.First, source, value.Artifact);
        var second = value.Second is { } pinned ? new DocumentSaveRemainderSecondCapture(pinned.OperationId,
            pinned.Artifact, new(origin, pinned.Source.Image, pinned.Source.Properties))
        { PreAdmissionRejection = pinned.PreAdmissionRejection } : null;
        return new(capture, value.State, second);
    }

    /// <summary>Фиксирует точное пространство стенда вызывающей стороны для строгой закрытой сериализации без полиморфного JSON.</summary>
    internal static StandSavedRemainder RemainderIntent(DocumentSaveRemainderPersistenceCapture capture)
    {
        capture.Validate();
        var baseline = capture.Source.Baseline;
        var source = new StandCatalogSource(((SimulatorDocumentContext)baseline.Origin).CatalogId, baseline.Image, baseline.Properties);
        return new(capture.RetentionOperationId, capture.First, capture.Source.DraftId, capture.Source.GraphRevision, source,
            capture.Remainder, DocumentSaveRemainderPersistenceState.Intent, null);
    }

    /// <summary>Требует совпадения каждого неизменного поля сопоставления, кроме монотонного состояния и второй истории, с запрошенным сопутствующим файлом.</summary>
    internal static bool MatchesRemainder(StandSavedRemainder value, DocumentSaveRemainderPersistenceCapture capture) =>
        JsonSerializer.Serialize(value with { State = DocumentSaveRemainderPersistenceState.Intent, Second = null }, Json) ==
        JsonSerializer.Serialize(RemainderIntent(capture), Json);

    /// <summary>Сравнивает существующее второе закрепление без замены непрозрачного токена артефакта и зафиксированного текущего источника.</summary>
    internal static bool MatchesRemainderSecond(StandSavedRemainderSecond value, DocumentSaveRemainderSecondCapture second) =>
        JsonSerializer.Serialize(value with { PreAdmissionRejection = null }, Json) ==
        JsonSerializer.Serialize(RemainderSecond(second) with { PreAdmissionRejection = null }, Json);

    /// <summary>Делает плоскими только ранее проверенные вторые данные имитатора.</summary>
    internal static StandSavedRemainderSecond RemainderSecond(DocumentSaveRemainderSecondCapture second) =>
        new(second.OperationId, second.Artifact, new(((SimulatorDocumentContext)second.Baseline.Origin).CatalogId,
            second.Baseline.Image, second.Baseline.Properties))
        { PreAdmissionRejection = second.PreAdmissionRejection };
}
