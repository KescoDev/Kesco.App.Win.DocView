namespace DocView.Application;

/// <summary>Текущие полномочия закрытого редактирования зарегистрированного неархивированного факса, отдельные от архивных метаданных и прав записи.</summary>
/// <remarks>Called before editor actions/render publication. Actual source descriptor/seal and acquisition
/// association are rechecked without copying; the session owns its immutable working lease independently.
/// Implementations own finite read deadlines. No SQL, archive stamp or saved-content authority is granted.</remarks>
public interface IFaxAcquisitionEditingAuthorityReader
{
    /// <summary>Проверяет исходный источник, исполнителя, пространство имён и текущее несвязанное состояние получения.</summary>
    Task<DocumentEditingAvailability> RecheckEditingSourceAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token);
}

/// <summary>Полномочия сеанса; общий механизм страниц сопровождается ровно одним фактическим архивным источником или источником получения.</summary>
internal interface IDocumentEditingSourceAuthority
{
    Guid? LocalSourceId => null;
    /// <summary>Фактическое архивное исходное состояние, отсутствующее у получения; не создаётся из закрытых идентификаторов черновика.</summary>
    DocumentEditingAccess? ArchiveAccess { get; }
    /// <summary>Фактически зарегистрированный неархивированный источник, отсутствующий у архивных сеансов.</summary>
    AcquiredFaxDocumentSaveSource? Acquisition { get; }
    /// <summary>Возвращает текущую доступность зафиксированных данных без изменения графа и владения ресурсами.</summary>
    Task<DocumentEditingAvailability> RecheckAsync(CancellationToken token);
    /// <summary>Допуск без изменений с последующей полной свежей проверкой после отрисовки или осмотра.</summary>
    Task<DocumentEditingAvailability> RecheckForPreviewAsync(CancellationToken token) => RecheckAsync(token);
    /// <summary>Свежие сведения для публикации; разрешения читаются последними после операции с исходным файлом.</summary>
    Task<DocumentEditingAvailability> RecheckPreviewPublicationAsync(CancellationToken token) => RecheckAsync(token);
    Task<IReadOnlyDictionary<int,int>> ReadDisplayRotationsAsync(CancellationToken token) => Task.FromResult<IReadOnlyDictionary<int,int>>(new Dictionary<int,int>());
    /// <summary>Повороты зафиксированного физического источника без нового чтения полномочий и каталога.</summary>
    Task<IReadOnlyDictionary<int, int>> ReadThumbnailRotationsAsync(IReadOnlyList<int> pages, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (ArchiveAccess is not null) throw new NotSupportedException("Archive rotation batch provider is required.");
        return Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>());
    }
}

/// <summary>Сохраняет исходные проверки архивного доступа, подписей и полной версии для существующих сеансов редактирования и сохранения.</summary>
internal sealed class ArchivedEditingSourceAuthority(DocumentEditingAccess access, DocumentEditingAccessService authorization)
    : IDocumentEditingSourceAuthority
{
    public DocumentEditingAccess ArchiveAccess { get; } = access ?? throw new ArgumentNullException(nameof(access));
    public AcquiredFaxDocumentSaveSource? Acquisition => null;
    public Task<IReadOnlyDictionary<int, int>> ReadThumbnailRotationsAsync(IReadOnlyList<int> pages, CancellationToken token)
        => authorization.ReadThumbnailRotationsAsync(ArchiveAccess, pages, token);
    public Task<IReadOnlyDictionary<int,int>> ReadDisplayRotationsAsync(CancellationToken token) => authorization.ReadDisplayRotationsAsync(ArchiveAccess,token);
    public async Task<DocumentEditingAvailability> RecheckAsync(CancellationToken token) =>
        (await authorization.RecheckAsync(ArchiveAccess, token).ConfigureAwait(false)).Availability;
    public async Task<DocumentEditingAvailability> RecheckForPreviewAsync(CancellationToken token) =>
        (await authorization.RecheckForPreviewAsync(ArchiveAccess, token).ConfigureAwait(false)).Availability;
    public async Task<DocumentEditingAvailability> RecheckPreviewPublicationAsync(CancellationToken token) =>
        (await authorization.RecheckPreviewPublicationAsync(ArchiveAccess, token).ConfigureAwait(false)).Availability;
}

/// <summary>Связывает общий механизм закрытых страниц с реальным источником факса без подстановок архивных идентификаторов и свойств.</summary>
internal sealed class FaxEditingSourceAuthority(AcquiredFaxDocumentSaveSource source, IFaxAcquisitionEditingAuthorityReader reader)
    : IDocumentEditingSourceAuthority
{
    public DocumentEditingAccess? ArchiveAccess => null;
    public AcquiredFaxDocumentSaveSource Acquisition { get; } = source ?? throw new ArgumentNullException(nameof(source));
    public async Task<DocumentEditingAvailability> RecheckAsync(CancellationToken token)
    {
        var current = await reader.RecheckEditingSourceAsync(Acquisition, token).ConfigureAwait(false);
        if (!Enum.IsDefined(current)) throw new InvalidDataException("Invalid acquisition edit availability.");
        return current;
    }
}
