using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Строгий закрытый репозиторий сопоставления и условной замены полномочий отдельного сохранения; решения маршрута остаются у владельцев.</summary>
/// <remarks>Validates configured actor/archive/root, complete snapshot shapes and references before any metadata write.
/// The opaque filesystem port owns IO/deadlines. Caller owns awaited tasks and never retries unknown publication.
/// No SQL, native finalizer, dirty checkpoint or guessed identity is supplied by this repository.</remarks>
internal sealed partial class StandSaveCatalogRepository(ProcessStandSaveCatalog storage, int actorId, int archiveId, string standRoot)
{
    internal const int MaximumDocuments = 256, MaximumImages = 1024, MaximumOperations = 256, MaximumLinks = 8192;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 32,
        IgnoreReadOnlyProperties = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };
    private readonly string rootBinding = PrivateArchiveStageProtocol.ValidateStandRoot(standRoot);

    /// <summary>Наблюдает точную публикацию всей записи после потерянного ответа без повторения записи.</summary>
    /// <remarks>Caller still handles late cancellation and partial workflow outcomes. Independent ten-second
    /// observation can confirm only the exact requested digest; another revision or failed read preserves uncertainty.</remarks>
    internal async Task<StandCatalogRevision> WriteObservedAsync(StandCatalogRevision? original, StandSaveCatalog next, CancellationToken token)
    {
        Validate(next);
        string expected = Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(JsonSerializer.Serialize(next, Json))));
        try { return await WriteAsync(original, next, token).ConfigureAwait(false); }
        catch (Exception error) when (error is DocumentSaveOperationException or OperationCanceledException or TimeoutException)
        {
            try
            {
                using var observation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var actual = await ReadAsync(observation.Token).ConfigureAwait(false);
                if (actual is not null && actual.Sha256 == expected) return actual;
            }
            catch { /* Исходная неопределённость публикации сохраняется и не преобразуется в повтор. */ }
            throw;
        }
    }

    /// <summary>Читает одно строгое фактическое закрытое состояние либо отсутствие; неверное состояние не становится пустым и новым каталогом.</summary>
    internal async Task<StandCatalogRevision?> ReadAsync(CancellationToken token)
    {
        try
        {
            var current = await storage.ReadAsync(token).ConfigureAwait(false);
            if (current is null) return null;
            var state = JsonSerializer.Deserialize<StandSaveCatalog>(current.Record, Json) ?? throw new InvalidDataException();
            Validate(state); return new(state, current.Sha256);
        }
        catch (PrivateStandCatalogException error) { throw Map(error); }
        catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException)
        { throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt); }
        catch (TimeoutException) { throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (IOException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
    }

    /// <summary>Публикует проверенную следующую полную версию; начальная публикация — пустое исключительное пространство, а не импортированное реальное состояние.</summary>
    internal async Task<StandCatalogRevision> WriteAsync(StandCatalogRevision? original, StandSaveCatalog next, CancellationToken token)
    {
        try
        {
            Validate(next);
            if (original is null)
            {
                if (next.Revision != 1 || next.NextDocumentId != 1 || next.NextImageId != 1 || next.NextPersonRoleId != 1 || next.NextSignatureId != 1 ||
                    !next.Documents.IsEmpty || !next.Images.IsEmpty || !next.Operations.IsEmpty || !next.Links.IsEmpty || !next.Faxes.IsEmpty || !next.DeletedImages.IsEmpty || !next.Remainders.IsEmpty || !next.FaxAcquisitions.IsEmpty || !next.FaxSources.IsEmpty || !next.PrintedReplacements.IsEmpty || !next.CompletionAttempts.IsEmpty)
                    throw new InvalidDataException("Invalid first simulator namespace.");
            }
            else
            {
                Validate(original.State);
                if (!PrivateStandCatalogProtocol.IsDigest(original.Sha256) || next.CatalogId != original.State.CatalogId ||
                    original.State.Revision == long.MaxValue || next.Revision != original.State.Revision + 1 ||
                    next.NextDocumentId < original.State.NextDocumentId || next.NextImageId < original.State.NextImageId ||
                    next.NextPersonRoleId < original.State.NextPersonRoleId || next.NextSignatureId < original.State.NextSignatureId)
                    throw new InvalidDataException("Invalid standalone revision progression.");
                PreserveOperations(original.State, next);
                PreserveDeletions(original.State, next);
                PreservePrintedReplacements(original.State, next);
                PreserveRemainders(original.State, next);
                PreserveFaxAcquisitions(original.State, next);
                PreserveCompletionAttempts(original.State, next);
            }
            string record = JsonSerializer.Serialize(next, Json);
            if (Utf8.GetByteCount(record) > PrivateStandCatalogProtocol.MaximumPayloadBytes)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            await storage.WriteAsync(record, original?.Sha256, token).ConfigureAwait(false);
            // Техническое подтверждение независимо прочитало точные штатно опубликованные байты и вычислило их хеш под своей блокировкой.
            return new(next, Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(record))));
        }
        catch (PrivateStandCatalogException error) { throw Map(error); }
        catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException)
        { throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt); }
        catch (TimeoutException) { throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (IOException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
    }

    /// <summary>Проверяет пространство, границы и сохранённые перекрёстные ссылки без замены допуска маршрута, прав и версии источника.</summary>
    private void Validate(StandSaveCatalog state)
    {
        if (actorId <= 0 || archiveId <= 0 || state.Version != 1 || state.CatalogId == Guid.Empty || state.ActorId != actorId ||
            state.ArchiveId != archiveId || !string.Equals(PrivateArchiveStageProtocol.ValidateStandRoot(state.StandRoot), rootBinding,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            state.Revision <= 0 || state.NextDocumentId <= 0 || state.NextImageId <= 0 || state.NextPersonRoleId <= 0 || state.NextSignatureId <= 0)
            throw new InvalidDataException("Invalid standalone authority binding.");
        Bound(state.Documents, MaximumDocuments); Bound(state.Images, MaximumImages); Bound(state.Operations, MaximumOperations);
        Bound(state.Links, MaximumLinks); Bound(state.Faxes, MaximumLinks);
        if (state.Documents.Any(x => x.Metadata is null) || state.Images.Any(x => x.Metadata is null) ||
            state.Operations.Any(x => x.Identities is null || x.Intent is null || x.Stage is null || x.Stage.Artifact is null || x.Proof is null))
            throw new InvalidDataException("Missing standalone revision facts.");
        Unique(state.Documents.Select(x => x.Metadata.DocumentId)); Unique(state.Images.Select(x => x.Metadata.ImageId));
        if (state.Operations.Any(x => x.OperationId == Guid.Empty) || state.Operations.Select(x => x.OperationId).Distinct().Count() != state.Operations.Length)
            throw new InvalidDataException("Invalid standalone operation identities.");
        var documents = state.Documents.ToDictionary(x => x.Metadata.DocumentId);
        var images = state.Images.ToDictionary(x => x.Metadata.ImageId);
        var operations = state.Operations.ToDictionary(x => x.OperationId);
        var imageDocuments = state.Images.Select(x => x.Metadata.DocumentId).ToHashSet();
        foreach (var document in state.Documents)
        {
            Property(document.Metadata);
            if (document.Metadata.DocumentId >= state.NextDocumentId || document.Metadata.Persons.Any(x => x.Id >= state.NextPersonRoleId) ||
                document.Metadata.Signatures.Any(x => x.Id >= state.NextSignatureId) || document.MainImageId is { } main &&
                (!images.TryGetValue(main, out var image) || image.Metadata.DocumentId != document.Metadata.DocumentId) ||
                !document.Metadata.HasElectronicData && !imageDocuments.Contains(document.Metadata.DocumentId))
                throw new InvalidDataException("Invalid standalone document content references.");
        }
        Unique(state.Documents.SelectMany(x => x.Metadata.Persons).Select(x => x.Id));
        Unique(state.Documents.SelectMany(x => x.Metadata.Signatures).Select(x => x.Id));
        foreach (var image in state.Images)
        {
            Image(image.Metadata);
            if (image.Metadata.ImageId >= state.NextImageId || !documents.ContainsKey(image.Metadata.DocumentId) ||
                !operations.TryGetValue(image.OperationId, out var operation) || operation.Phase == StandCatalogSavePhase.Reserved ||
                operation.Identities.DocumentId != image.Metadata.DocumentId || operation.Identities.ImageId != image.Metadata.ImageId ||
                image.Metadata.Pages != operation.Stage.Artifact.Pages || image.Metadata.Bytes != operation.Stage.Artifact.Bytes ||
                image.Metadata.Format != (operation.Stage.Artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF"))
                throw new InvalidDataException("Invalid standalone image ownership.");
        }
        foreach (var operation in state.Operations) Operation(state, operation);
        ValidateDeletions(state);
        ValidatePrintedReplacements(state);
        ValidateRemainders(state);
        ValidateFaxAcquisitions(state);
        ValidateCompletionAttempts(state);
        if (state.Links.Distinct().Count() != state.Links.Length || state.Links.Any(x => x.BasisId == x.ResultId ||
            !documents.ContainsKey(x.BasisId) || !documents.ContainsKey(x.ResultId) || x.FieldId is <= 0) ||
            state.Faxes.Distinct().Count() != state.Faxes.Length || state.Faxes.Any(x => x.FaxId <= 0 || !images.ContainsKey(x.ImageId)))
            throw new InvalidDataException("Invalid standalone relation references.");
    }

    /// <summary>Проверяет структуру закрытого зафиксированного намерения и подтверждения; существующая операция не даёт новой инструкции отправки.</summary>
    private void Operation(StandSaveCatalog state, StandCatalogOperation operation)
    {
        operation.Identities.Validate(); operation.Intent.Validate(); operation.Stage.Artifact.Validate();
        const DocumentSaveRequiredSteps all = DocumentSaveRequiredSteps.PropertiesAndPersons | DocumentSaveRequiredSteps.Links | DocumentSaveRequiredSteps.FaxAssociation;
        if (!Enum.IsDefined(operation.Phase) || operation.Stage.Token == Guid.Empty || operation.Stage.ArchiveId != archiveId || operation.Intent.ArchiveId != archiveId ||
            operation.Identities.DocumentId >= state.NextDocumentId || operation.Identities.ImageId >= state.NextImageId ||
            operation.Intent.DocumentId is { } target && target != operation.Identities.DocumentId ||
            operation.Intent.ImageId is { } targetImage && targetImage != operation.Identities.ImageId ||
            (operation.Required & ~all) != 0 || (operation.Required & DocumentSaveRequiredSteps.PropertiesAndPersons) == 0 ||
            (operation.Completed & ~operation.Required) != 0 || operation.Phase == StandCatalogSavePhase.Reserved && operation.Completed != DocumentSaveRequiredSteps.None ||
            operation.Phase == StandCatalogSavePhase.Reserved && operation.FinalizationStarted ||
            operation.Completed != DocumentSaveRequiredSteps.None && !operation.FinalizationStarted ||
            operation.Phase == StandCatalogSavePhase.Finalized && operation.Completed != operation.Required)
            throw new InvalidDataException("Invalid standalone operation evidence.");
        Bound(operation.Links, 1024);
        if (operation.Links.Select(x => (x.TargetId, x.Direction, x.FieldId)).Distinct().Count() != operation.Links.Length || operation.Links.Any(x => x.TargetId <= 0 || x.Baseline is null ||
            x.Baseline.DocumentId != x.TargetId || x.Direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results) || x.FieldId is <= 0) ||
            operation.Links.IsEmpty != ((operation.Required & DocumentSaveRequiredSteps.Links) == 0) ||
            (operation.Fax is null) != ((operation.Required & DocumentSaveRequiredSteps.FaxAssociation) == 0) || operation.Fax is { FaxId: <= 0 })
            throw new InvalidDataException("Invalid captured standalone completion.");
        foreach (var link in operation.Links) Property(link.Baseline);
        ValidateProof(operation);
        if (operation.PriorDocument is { } prior) { Property(prior); if (prior.DocumentId != operation.Identities.DocumentId) throw new InvalidDataException(); }
        if (operation.PriorImage is { } original) { Image(original); if (original.ImageId != operation.Identities.ImageId || original.DocumentId != operation.Identities.DocumentId) throw new InvalidDataException(); }
        if (operation.Source is { } source)
        {
            Property(source.Properties); Image(source.Image);
            if (source.CatalogId != state.CatalogId || source.Image.DocumentId != source.Properties.DocumentId) throw new InvalidDataException("Invalid standalone source namespace.");
        }
    }

    /// <summary>Проверяет полную структуру скаляров и массивов свойств и явного закрытого исполнителя; один снимок не даёт редактирования.</summary>
    private void Property(DocumentPropertySnapshot value)
    {
        if (value.Values is null || value.DocumentId <= 0 || value.ActorId != actorId || value.Values.TypeId <= 0 || value.Values.Name is null || value.Values.Name.Length > 100 ||
            value.Values.Number is null || value.Values.Number.Length > 50 || value.Values.Description is null || value.Values.Description.Length > 500 ||
            value.Values.Date is { Year: < 1753 } || value.SavedBy <= 0 || value.ModifiedBy <= 0 || value.AutoNumberMode is < 0 or > 255 ||
            (value.AllowedFields & ~DocumentPropertyFields.All) != 0) throw new InvalidDataException("Invalid standalone property shape.");
        Bound(value.Persons, 4096); Bound(value.Signatures, 4096);
        Unique(value.Persons.Select(x => x.Id)); Unique(value.Signatures.Select(x => x.Id));
        if (value.Persons.Any(x => x.PersonId <= 0 || x.ModifiedBy <= 0) ||
            value.Signatures.Any(x => x.ActorId <= 0 || x.EmployeeForId <= 0 || x.ImageId is <= 0)) throw new InvalidDataException("Invalid standalone property references.");
    }

    /// <summary>Проверяет только скалярные сохранённые сведения изображения; фактические байты и подтверждение повторного открытия принадлежат файловому адаптеру проверки.</summary>
    private static void Image(DocumentImageMetadata value)
    {
        if (value.ImageId <= 0 || value.DocumentId <= 0 || value.SavedBy <= 0 || value.ModifiedBy <= 0 || value.OriginalStorageId < 0 ||
            value.Pages is <= 0 or > DocumentEditingState.MaximumPages || value.Bytes is <= 0 or > 1024L * 1024 * 1024 ||
            value.Format is not ("TIF" or "PDF") || value.PrintedFormId is <= 0 || value.PrintedFormName is null || value.PrintedFormName.Length > 300)
            throw new InvalidDataException("Invalid standalone image shape.");
    }

    /// <summary>Отклоняет неверные и чрезмерные декодированные наборы до обхода метаданных и принятия ссылок.</summary>
    private static void Bound<T>(ImmutableArray<T> values, int maximum)
    { if (values.IsDefault || values.Length > maximum || values.Any(x => x is null)) throw new InvalidDataException("Invalid bounded standalone array."); }
    /// <summary>Не допускает создание неоднозначной закрытой версии повторными и подставными фактическими идентификаторами строк.</summary>
    private static void Unique(IEnumerable<int> values)
    { var captured = values.ToArray(); if (captured.Any(x => x <= 0) || captured.Distinct().Count() != captured.Length) throw new InvalidDataException("Invalid standalone identities."); }

    /// <summary>Требует точные сохранённые наблюдения групп вместо присваивания признаков завершения по произвольному наличию в каталоге.</summary>
    private void ValidateProof(StandCatalogOperation operation)
    {
        var proof = operation.Proof; Bound(proof.Links, 1024);
        bool properties = (operation.Completed & DocumentSaveRequiredSteps.PropertiesAndPersons) != 0;
        bool links = (operation.Completed & DocumentSaveRequiredSteps.Links) != 0;
        bool fax = (operation.Completed & DocumentSaveRequiredSteps.FaxAssociation) != 0;
        if ((proof.Properties is not null) != properties || (proof.Fax is not null) != fax || !links && !proof.Links.IsEmpty)
            throw new InvalidDataException("Contradictory standalone completion proof.");
        if (proof.Properties is { } current)
        { Property(current); if (current.DocumentId != operation.Identities.DocumentId) throw new InvalidDataException("Completion escaped standalone document."); }
        if (links)
        {
            var expected = operation.Links.Select(x => x.Direction == CatalogLinkDirection.Bases
                ? new StandCatalogLink(x.TargetId, operation.Identities.DocumentId, x.FieldId)
                : new StandCatalogLink(operation.Identities.DocumentId, x.TargetId, x.FieldId)).ToHashSet();
            if (proof.Links.Length != expected.Count || proof.Links.Distinct().Count() != proof.Links.Length || !expected.SetEquals(proof.Links))
                throw new InvalidDataException("Standalone link proof differs from capture.");
        }
        if (fax && (operation.Fax is null || proof.Fax!.FaxId != operation.Fax.FaxId || proof.Fax.Incoming != operation.Fax.Incoming ||
            proof.Fax.ImageId != operation.Identities.ImageId)) throw new InvalidDataException("Standalone fax proof differs from capture.");
    }

    /// <summary>Сохраняет точные идентичность и исходные данные операции и монотонную историю фаз и подтверждений при последующей публикации всего каталога.</summary>
    private static void PreserveOperations(StandSaveCatalog before, StandSaveCatalog after)
    {
        var next = after.Operations.ToDictionary(x => x.OperationId);
        foreach (var current in before.Operations)
        {
            if (!next.TryGetValue(current.OperationId, out var value) || (int)value.Phase < (int)current.Phase ||
                (int)value.Phase > (int)current.Phase + 1 || (current.Completed & ~value.Completed) != 0 ||
                current.FinalizationStarted && !value.FinalizationStarted ||
                Capture(current) != Capture(value)) throw new InvalidDataException("Standalone operation history changed.");
            if (current.Proof.Properties is { } properties && (value.Proof.Properties is null || !properties.HasSameRevision(value.Proof.Properties)) ||
                !current.Proof.Links.IsEmpty && !current.Proof.Links.SequenceEqual(value.Proof.Links) ||
                current.Proof.Fax is not null && current.Proof.Fax != value.Proof.Fax)
                throw new InvalidDataException("Standalone completion proof disappeared.");
        }
        static string Capture(StandCatalogOperation value) => JsonSerializer.Serialize(value with
        {
            Phase = StandCatalogSavePhase.Reserved,
            Completed = DocumentSaveRequiredSteps.None,
            FinalizationStarted = false,
            Proof = new(null, ImmutableArray<StandCatalogLink>.Empty, null)
        }, Json);
    }
    /// <summary>Передаёт слою приложения только замкнутые технические ошибки, а не закрытые данные и сообщения исключений файловой системы.</summary>
    private static DocumentSaveOperationException Map(PrivateStandCatalogException error) => new(error.Code switch
    {
        "Conflict" => DocumentSaveIssue.Conflict,
        "Capacity" => DocumentSaveIssue.Busy,
        "AccessDenied" => DocumentSaveIssue.Denied,
        "IntegrityViolation" => DocumentSaveIssue.InvalidReceipt,
        _ => DocumentSaveIssue.DependencyFailed
    });
}
