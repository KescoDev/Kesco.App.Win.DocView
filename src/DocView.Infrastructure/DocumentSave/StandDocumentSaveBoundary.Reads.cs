using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary : IDocumentPageRotationReader
{
    /// <inheritdoc />
    public Task<IReadOnlyDictionary<int, int>> ReadRotationsAsync(int imageId, IReadOnlyList<int> pages, CancellationToken token)
    {
        // Изображения стенда имеют только физически применённые повороты; у образца нет отдельного сохранённого поворота просмотра.
        token.ThrowIfCancellationRequested();
        if (imageId <= 0 || pages.Count > ThumbnailImageLoad.MaximumBatch || pages.Any(x => x < 0)) throw new ArgumentException("Invalid rotation batch.");
        return Task.FromResult<IReadOnlyDictionary<int, int>>(pages.Distinct().ToDictionary(x => x, _ => 0));
    }
    /// <summary>Читает ограниченный закрытый список документов для явного браузера стенда без байтов документов и миниатюр.</summary>
    public Task<ImmutableArray<DocumentPropertySnapshot>> ReadDocumentsAsync(SimulatorDocumentContext origin, CancellationToken token) =>
        OwnedAsync("ReadDocuments", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            return current.State.Documents.Select(x => x.Metadata).OrderByDescending(x => x.SavedAt).ThenByDescending(x => x.DocumentId).ToImmutableArray();
        }, token);
    /// <summary>Читает текущее исходное состояние свойств стенда только после точных проверок источника каталога и исполнителя.</summary>
    public Task<DocumentPropertySnapshot?> ReadPropertiesAsync(DocumentReadContext origin, int documentId, CancellationToken token) =>
        OwnedAsync<DocumentPropertySnapshot?>("ReadProperties", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return null;
            return current.State.Documents.SingleOrDefault(x => x.Metadata.DocumentId == documentId)?.Metadata;
        }, token);

    /// <summary>Отложенно читает метаданные содержимого стенда без открытия файлов, создания миниатюр и копирования растров страниц.</summary>
    Task<DocumentContentSnapshot?> IDocumentContentReader.ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token) =>
        OwnedAsync<DocumentContentSnapshot?>("ReadContent", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return null;
            var document = current.State.Documents.SingleOrDefault(x => x.Metadata.DocumentId == documentId);
            return document is null ? null : new(documentId, document.MainImageId, document.Metadata.HasElectronicData,
                current.State.Images.Where(x => x.Metadata.DocumentId == documentId).Select(x => x.Metadata).ToArray());
        }, token);

    /// <inheritdoc />
    public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext origin, int documentId, int imageId, int pageIndex, CancellationToken token) =>
        OwnedAsync<DocumentImagePage?>("ReadPage", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return null;
            var image = current.State.Images.SingleOrDefault(x => x.Metadata.ImageId == imageId && x.Metadata.DocumentId == documentId)?.Metadata;
            return image is null || pageIndex < 0 || pageIndex >= image.Pages ? null : new(image, 0);
        }, token);

    /// <summary>Возвращает только настроенную отдельную копию; имена операций определяет средство разрешения источников стенда.</summary>
    Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext origin, int documentId, int imageId, CancellationToken token) =>
        OwnedAsync<IReadOnlyList<ArchiveImageLocation>?>("ReadLocation", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return null;
            return current.State.Images.Any(x => x.Metadata.ImageId == imageId && x.Metadata.DocumentId == documentId)
                ? [new ArchiveImageLocation(archiveId, "Стенд сохранения", standRoot, true)] : [];
        }, token);

    /// <summary>Определяет только точное текущее отдельное содержимое для неизменного копирования редактором; вызывающая сторона проверяет хеш копии и повторяет проверку состояния.</summary>
    /// <remarks>No raw path leaves Infrastructure. The source is immutable operation content, not a name/date match;
    /// archive pointer changes or property/rights changes invalidate the subsequent full recheck.</remarks>
    internal Task<StandEditingSource> ResolveEditingSourceAsync(DocumentEditingAccess access, CancellationToken token) =>
        ReadSourceBindingAsync(access, verifyOwnership: true, token);

    /// <summary>Читает только текущую закрытую привязку после уже проверенного импорта рабочей копии; само по себе подтверждения содержимого не создаёт.</summary>
    internal Task<StandEditingSource> ReadEditingSourceBindingAsync(DocumentEditingAccess access, CancellationToken token) =>
        ReadSourceBindingAsync(access, verifyOwnership: false, token);

    /// <summary>Разделяет точный поиск источника и прав; только начальный допуск рабочей копии также наблюдает окончательные владение и файл.</summary>
    private Task<StandEditingSource> ReadSourceBindingAsync(DocumentEditingAccess access, bool verifyOwnership, CancellationToken token) =>
        OwnedAsync("ResolveSource", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, access.Origin);
            var properties = RequireDocument(current.State, access.Properties.DocumentId);
            var image = current.State.Images.SingleOrDefault(x => x.Metadata.ImageId == access.Image.ImageId);
            if (image is null || image.Metadata != access.Image || !properties.HasSameRevision(access.Properties))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var operation = RequireOperation(current.State, image.OperationId);
            _ = CurrentContent(current.State, operation, requireCompletionProof: false);
            if (verifyOwnership) await files.VerifyAsync(operation.OperationId, operation.Stage, ct).ConfigureAwait(false);
            return new StandEditingSource(files.ResolveForReopen(operation.OperationId, operation.Stage), operation.Stage.Artifact, image.OperationId);
        }, token);

    /// <summary>Перепроверяет полные текущие права, свойства, изображение и указатель после неизменного копирования без нового полного хеширования.</summary>
    internal Task<bool> RecheckEditingSourceAsync(DocumentEditingAccess access, StandEditingSource expected, CancellationToken token) =>
        OwnedAsync("RecheckSource", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, access.Origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return false;
            var properties = RequireDocument(current.State, access.Properties.DocumentId);
            var image = current.State.Images.SingleOrDefault(x => x.Metadata.ImageId == access.Image.ImageId);
            if (image is null || image.Metadata != access.Image || image.OperationId != expected.OperationId || !properties.HasSameRevision(access.Properties)) return false;
            var operation = RequireOperation(current.State, image.OperationId);
            _ = CurrentContent(current.State, operation, requireCompletionProof: false);
            return operation.Stage.Artifact == expected.Artifact && files.ResolveForReopen(operation.OperationId, operation.Stage) == expected.Path;
        }, token);

    /// <summary>Проверяет текущие закрытые сведения справочников для стендового чтения и проверки свойств, а не реальной записи.</summary>
    internal async Task<DocumentPropertyFacts?> ReadPropertyFactsAsync(DocumentReadContext origin, int documentId, DocumentPropertyDraft draft, CancellationToken token)
    {
        if (await ReadPropertiesAsync(origin, documentId, token).ConfigureAwait(false) is null) return null;
        var facts = Volatile.Read(ref directory);
        var type = facts.Types.SingleOrDefault(x => x.TypeId == draft.Values.TypeId);
        return !facts.ActorEnabled || type is null ? null : new(type.TypeId, type.HasCustomName, type.CountryConfirmationRequired,
            !draft.EditablePersonIds.IsDefault && draft.EditablePersonIds.All(facts.VisiblePersonIds.Contains));
    }
}

/// <summary>Закрытая привязка отдельного источника; путь, хеш и полномочия каталога не появляются в форматировании записи.</summary>
internal sealed record StandEditingSource(string Path, DocumentSaveArtifact Artifact, Guid OperationId)
{
    public override string ToString() => nameof(StandEditingSource);
}

/// <summary>Явный адаптер чтения свойств стенда для проверок доступа редактора; не разрешает реальные и имитируемые изменения свойств.</summary>
internal sealed class StandDocumentSavePropertyReader(StandDocumentSaveBoundary owner) : IDocumentPropertyStore
{
    public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token) => owner.ReadPropertiesAsync(context, documentId, token);
    public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token) =>
        owner.ReadPropertyFactsAsync(context, documentId, draft, token);
    /// <summary>Отклоняет ошибочно подключённое изменение до ввода-вывода; адаптер существует только для независимого чтения исходного состояния стенда.</summary>
    public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); return Task.FromResult(new DocumentPropertyWrite(DocumentPropertyWriteOutcome.Denied));
    }
}
