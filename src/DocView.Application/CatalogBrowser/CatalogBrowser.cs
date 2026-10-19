using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Граница каталога. Начальная загрузка сеанса сохраняет прежнюю инициализацию поставщика; остальные чтения проверяют видимость.</summary>
public interface ICatalogReader
{
    /// <summary>Загружает зарегистрированную личность и настройки; первая загрузка поставщика может сохранять прежние эффекты значений по умолчанию, резервного выбора и активности.</summary>
    Task<CatalogSession?> ReadSessionAsync(CancellationToken token);
    /// <summary>Читает одну страницу непосредственных потомков в зафиксированном контексте, включая вложенные замены типов.</summary>
    Task<CatalogNodePage> ReadChildrenAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token);
    /// <summary>Находит смещение одной отображаемой страницы в ограниченном исходном результате дочерних элементов поставщика.</summary>
    Task<int?> LocateChildAsync(CatalogPath parent, CatalogPath child, CatalogPreferences preferences, CancellationToken token);
    /// <summary>Восстанавливает сохранённый путь исходной операцией полного пути; не предоставляет доступ к документам.</summary>
    Task<IReadOnlyList<CatalogPath>> ReadRouteAsync(CatalogPath path, CatalogPreferences preferences, CancellationToken token);
    /// <summary>Читает одну страницу ограниченных метаданных отображения, выбранных сервером по исходным правилам.</summary>
    Task<CatalogDocumentPage> ReadDocumentsAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token);
    /// <summary>Применяет исходное сопоставление полного пути к подсказке каталога, отдельно наблюдая изменения настроек.</summary>
    Task<CatalogResolution> ResolveAsync(int documentId, CatalogPath preferred, CatalogPreferences preferences, CancellationToken token);
    /// <summary>Читает разрешённую карточку метаданных, не отмечая сообщения прочитанными и не предполагая наличие в рабочем списке.</summary>
    Task<DocumentDetails?> ReadDetailsAsync(int documentId, CatalogPath path, CatalogPreferences preferences, CancellationToken token);
    /// <summary>Возвращает одну страницу прямых связей; вызывающая сторона защищается от циклов и не загружает граф рекурсивно.</summary>
    Task<CatalogDocumentPage> ReadLinkedAsync(int documentId, CatalogLinkDirection direction, PageRequest page, CancellationToken token);
}
/// <summary>Исходная операция полного пути для зафиксированного возврата или сохранения вне каталога, без выдуманной замены подсказки.</summary>
public interface ICatalogOriginalPathResolver
{
    /// <summary>Сохраняет исходную подсказку и серверные правила сброса даты; при ошибке ответа может потребоваться сверка настроек.</summary>
    Task<CatalogResolution> ResolveOriginalAsync(int documentId, CatalogResolutionHint hint, CatalogPreferences preferences, CancellationToken token);
}
/// <summary>Независимый от поставщика отложенный поиск в каталоге; вызывающая сторона сохраняет исходный буквальный текст.</summary>
public interface ILookupReader
{
    /// <summary>Ищет в одном разрешённом каталоге по буквальной подстроке с ограничением результата; выбор автоматически не меняется.</summary>
    Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token);
}
/// <summary>Запись настроек каталога сохраняет остальные настройки и повторно проверяет оператора, организацию и условие сравнения перед заменой.</summary>
public interface ICatalogSettingsStore
{
    /// <summary>Выполняет исходную инициализацию настроек, затем меняет только поля каталога относительно зафиксированного или первоначально загруженного состояния.</summary>
    Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected, CancellationToken token);
}
/// <summary>Отдельное изменение полномочий для совместного доступа к текущему составу папки каталога.</summary>
public interface ICatalogShareStore
{
    /// <summary>Проверяет известные конфликты контекста до исходной серверной выдачи доступа; не гарантирует атомарность проверки и фиксации.</summary>
    Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request, CancellationToken token);
}
/// <summary>Безопасная ошибка сохранения; перед повторной записью может потребоваться сверка с достоверным состоянием.</summary>
public sealed class CatalogAccessException(Guid operationId, bool commitOutcomeUnknown) : Exception("Не удалось выполнить операцию каталога. Обновите данные перед повтором.")
{
    /// <summary>Связывает безопасную ошибку интерфейса с централизованной диагностикой поставщика.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>При ошибке ответа на запись вызывающая сторона не может определить, была ли фиксация.</summary>
    public bool CommitOutcomeUnknown { get; } = commitOutcomeUnknown;
}
/// <summary>Предупреждение о превышении исходной ёмкости метаданных; текущее дерево и страница сохраняются до явного обновления.</summary>
public sealed class CatalogCapacityException(bool mayHaveChangedSettings) : Exception("Ветка каталога слишком велика. Уточните группировку или фильтры и обновите каталог.")
{
    /// <summary>Исходная процедура могла инициализировать настройки до возврата слишком большого ответа.</summary>
    public bool MayHaveChangedSettings { get; } = mayHaveChangedSettings;
}

/// <summary>Управляет навигацией архива, настройками каталога, поиском и явной выдачей доступа к папкам.</summary>
/// <remarks>Presentation owns/awaits tasks; no UI dispatcher is captured. Operations propagate cancellation
/// and a deadline, never retry automatically. Share preserves its original procedure boundary; preferences use guarded writes.
/// Read pages are independently consistent; context changes are reported rather than rebasing writes.</remarks>
public sealed partial class CatalogBrowser(ICatalogReader reader, ILookupReader lookups, ICatalogSettingsStore settings,
    ICatalogShareStore shares, ILogger<CatalogBrowser> logger, TimeSpan? timeout = null)
{
    private readonly TimeSpan deadline = timeout ?? TimeSpan.FromSeconds(30);
    private IPinnedDocumentStore Pins => reader as IPinnedDocumentStore ?? throw new NotSupportedException("Pinned document adapter unavailable.");
    /// <summary>Загружает существующие настройки DocumentNode, не создавая и не восстанавливая их.</summary>
    public Task<PinnedDocumentSettings?> PinnedAsync(CancellationToken token) => Run("Catalog.Pins", Pins.ReadPinnedAsync, token);
    /// <summary>Разрешает ограниченный набор закреплённых названий с проверкой полномочий текущего пользователя.</summary>
    public Task<IReadOnlyList<CatalogDocument>> PinnedRowsAsync(PinnedDocumentSettings settings, CancellationToken token) => Run("Catalog.PinRows", ct => Pins.ReadPinnedRowsAsync(settings, ct), token);
    /// <summary>Читает строку прямой связи в её независимом контексте закреплённого документа.</summary>
    public Task<DocumentDetails?> NodeDetailsAsync(DocumentNodeContext context, int id, CancellationToken token) => Run("Catalog.NodeDetails", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(context.RootDocumentId);
        if (!Enum.IsDefined(context.Direction)) throw new ArgumentException("Unknown relation direction.");
        var details = await Pins.ReadNodeDetailsAsync(context, id, ct); if (details is not null && details.DocumentId != id) throw new InvalidDataException("Wrong linked document."); return details;
    }, token);
    /// <summary>Меняет только исходную настройку закрепления; при неопределённом результате требует сверки.</summary>
    public Task<CatalogWriteReceipt> SavePinnedAsync(PinnedDocumentSettings value, PinnedDocumentSettings expected, CancellationToken token) => Run("Catalog.SavePins", ct =>
    { PinnedDocumentSettings.ValidateEdit(value, expected); return Pins.SavePinnedAsync(value, expected, ct); }, token);
    /// <summary>Загружает существующие настройки; инициализация остаётся явной пользовательской операцией.</summary>
    public Task<CatalogSession?> SessionAsync(CancellationToken token) => Run("Catalog.Session", async ct =>
    { var session = await reader.ReadSessionAsync(ct).ConfigureAwait(false); if (session?.EmployeeId is <= 0) throw new InvalidDataException("Invalid catalog principal."); return session; }, token);
    /// <summary>Загружает только запрошенных непосредственных потомков; проверяет постоянные идентификаторы до выдачи результата.</summary>
    public Task<CatalogNodePage> ChildrenAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Run("Catalog.Children", async ct =>
    {
        ValidateContext(path, preferences);
        var result = await reader.ReadChildrenAsync(path, preferences, page, ct).ConfigureAwait(false);
        if (result.Items.Count > page.Size || result.Items.Select(x => x.Path.Value).Distinct().Count() != result.Items.Count || result.Items.Any(x => !preferences.Accepts(x.Path) || !Enum.IsDefined(x.Kind)))
            throw new InvalidDataException("Invalid catalog node page.");
        return result;
    }, token);
    /// <summary>Находит сохранённый выбор в одном ограниченном исходном наборе потомков, не создавая все узлы отображения.</summary>
    public Task<int?> LocateChildAsync(CatalogPath parent, CatalogPath child, CatalogPreferences prefs, CancellationToken token) => Run("Catalog.Locate", async ct =>
    { ValidateContext(parent, prefs); ValidateContext(child, prefs); var offset = await reader.LocateChildAsync(parent, child, prefs, ct); if (offset is { } position && (position < 0 || position % 100 != 0)) throw new InvalidDataException("Invalid child offset."); return offset; }, token);
    /// <summary>Читает предков сохранённого пути; при отложенном восстановлении повторно проверяет существование и видимость потомков.</summary>
    public Task<IReadOnlyList<CatalogPath>> RouteAsync(CatalogPath path, CatalogPreferences prefs, CancellationToken token) => Run("Catalog.Route", async ct =>
    {
        ValidateContext(path, prefs); var route = await reader.ReadRouteAsync(path, prefs, ct);
        if (route.Count == 0 || route.Count > 131 || route[0] != CatalogPath.Root || route[^1] != path || route.Any(x => !prefs.Accepts(x))) throw new InvalidDataException("Invalid route."); return route;
    }, token);
    /// <summary>Загружает одну видимую область документов; промежуточные пути могут намеренно не показывать документы.</summary>
    public Task<CatalogDocumentPage> DocumentsAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Run("Catalog.Documents", async ct =>
    {
        ValidateContext(path, preferences);
        var result = await reader.ReadDocumentsAsync(path, preferences, page, ct).ConfigureAwait(false); ValidatePage(result, page); return result;
    }, token);
    /// <summary>Использует исходное сопоставление подсказки каталога; сверяет только подтверждённые изменения серверных настроек.</summary>
    public Task<CatalogResolution> ResolveAsync(int id, CatalogPath preferred, CatalogPreferences preferences, CancellationToken token) => Run("Catalog.Resolve", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); ArgumentNullException.ThrowIfNull(preferred); ArgumentNullException.ThrowIfNull(preferences);
        var result = await reader.ResolveAsync(id, preferred, preferences, ct).ConfigureAwait(false);
        ValidateResolution(result, preferences);
        return result;
    }, token);
    /// <summary>Выполняет исходную операцию полного пути для явно зафиксированного контекста возврата, не создавая источник неявно.</summary>
    public Task<CatalogResolution> ResolveOriginalAsync(int id, CatalogResolutionHint hint, CatalogPreferences preferences, CancellationToken token) => Run("Catalog.ResolveOriginal", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); ArgumentNullException.ThrowIfNull(hint);
        ArgumentNullException.ThrowIfNull(preferences);
        var port = reader as ICatalogOriginalPathResolver ?? throw new NotSupportedException("Original return-path capability unavailable.");
        var result = await port.ResolveOriginalAsync(id, hint, preferences, ct).ConfigureAwait(false);
        ValidateResolution(result, preferences); return result;
    }, token);
    /// <summary>Проверяет ограниченный независимый маршрут по исходному или явно согласованному сеансу, но не предоставляет полномочий сохранения.</summary>
    private static void ValidateResolution(CatalogResolution result, CatalogPreferences preferences)
    {
        if (result.ReconciledSession is { } session)
        {
            if (session.EmployeeId <= 0 || session.Preferences is null) throw new InvalidDataException("Invalid reconciled catalog session.");
            preferences = session.Preferences;
        }
        if (result.Path is { } path)
        {
            ValidateContext(path, preferences);
            if (result.Route is { } route && (route.Count > 131 || route.Count == 0 || route[0] != CatalogPath.Root || route[^1] != path || route.Distinct().Count() != route.Count || route.Any(x => !preferences.Accepts(x))))
                throw new InvalidDataException("Invalid catalog route.");
        }
    }
    /// <summary>Загружает метаданные только выбранного документа с зафиксированными фильтрами каталога.</summary>
    public Task<DocumentDetails?> DetailsAsync(int id, CatalogPath path, CatalogPreferences preferences, CancellationToken token) => Run("Catalog.Details", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); ValidateContext(path, preferences);
        var result = await reader.ReadDetailsAsync(id, path, preferences, ct).ConfigureAwait(false);
        if (result is not null && result.DocumentId != id) throw new InvalidDataException("Wrong catalog document."); return result;
    }, token);
    /// <summary>Читает ограниченное подменю лиц документа; поставщик повторно проверяет точный контекст источника перед раскрытием имён.</summary>
    public Task<LookupPage> DocumentPeopleAsync(DocumentReadContext context, int id, PageRequest page, CancellationToken token) => Run("Catalog.DocumentPeople", async ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var port = reader as IDocumentPeopleReader ?? throw new NotSupportedException("Document people are unavailable.");
        var result = await port.ReadDocumentPeopleAsync(context, id, page, ct).ConfigureAwait(false);
        if (result.Items.Count > page.Size || result.Items.Any(x => x.Id <= 0) || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid document people page.");
        return result;
    }, token);
    /// <summary>Загружает одну видимую область всплывающего списка связей с проверкой и сроком, не выполняя переходов и записи настроек.</summary>
    public Task<DocumentLinkTreePage> LinkTreeAsync(DocumentReadContext context, int id, CatalogLinkDirection direction,
        DocumentLinkNodeKey? parent, DocumentLinkViewPreferences preferences, PageRequest page, CancellationToken token) => Run("Catalog.LinkTree", async ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentNullException.ThrowIfNull(preferences); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        if (direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results) || parent is { Id: <= 0 } || parent is { Kind: DocumentLinkNodeKind.Document }
            || parent is { } key && !Enum.IsDefined(key.Kind)) throw new ArgumentException("Invalid link tree context.");
        var port = reader as IDocumentLinkTreeReader ?? throw new NotSupportedException("Link tree is unavailable.");
        var result = await port.ReadLinkTreeAsync(context, id, direction, parent, preferences, page, ct).ConfigureAwait(false);
        if (result.Items.Count > page.Size || result.Items.Select(x => x.Key).Distinct().Count() != result.Items.Count ||
            result.Items.Any(x => x.Key.Id <= 0 || !Enum.IsDefined(x.Key.Kind) ||
                (x.Key.Kind == DocumentLinkNodeKind.Document ? x.DocumentId is not > 0 || x.HasChildren || x.Document?.DocumentId != x.DocumentId : x.DocumentId is not null || x.Document is not null || !x.HasChildren))
            || parent is not null && result.Items.Any(x => x.Key.Kind != DocumentLinkNodeKind.Document)) throw new InvalidDataException("Invalid link tree page.");
        return result;
    }, token);
    /// <summary>Определяет доступность кнопки связей разрешённой проверкой наличия, без предварительной загрузки дерева.</summary>
    public Task<bool> HasDirectLinksAsync(DocumentReadContext context, int id, CancellationToken token) => Run("Catalog.HasLinks", ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        return (reader as IDocumentLinkTreeReader ?? throw new NotSupportedException("Links are unavailable.")).HasDirectLinksAsync(context, id, ct);
    }, token);
    /// <summary>Загружает одну страницу прямых связей; представление должно явно запросить следующие уровни.</summary>
    public Task<CatalogDocumentPage> LinkedAsync(int id, CatalogLinkDirection direction, PageRequest page, CancellationToken token) => Run("Catalog.Linked", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        var result = await reader.ReadLinkedAsync(id, direction, page, ct).ConfigureAwait(false); ValidatePage(result, page); return result;
    }, token);
    /// <summary>Загружает ограниченный набор буквальных названий каталогов, не меняя существующее значение редактора.</summary>
    public Task<LookupPage> LookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token) => Run("Catalog.Lookup", async ct =>
    {
        if (!Enum.IsDefined(kind) || text is null || text.Length > 300) throw new ArgumentException("Invalid catalog lookup.");
        var result = await lookups.ReadLookupAsync(kind, text, page, ct).ConfigureAwait(false);
        if (result.Items.Count > page.Size || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count || result.Items.Any(x => x.Id < 0 || x.Id == 0 && kind != LookupKind.CurrentOrganization)) throw new InvalidDataException("Invalid lookup page.");
        return result;
    }, token);
    /// <summary>Явная инициализация или обновление в области владельца; перед повторной попыткой устаревший снимок нужно обновить.</summary>
    public Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected, CancellationToken token) => Run("Catalog.Preferences", ct => settings.SavePreferencesAsync(value, expected, ct), token);

    /// <summary>Читает ограниченный раздел выбора типов без фильтров архива по организации и дате.</summary>
    public Task<LookupPage> TypeLookupAsync(DocumentTypeLookupSection section, int? parentId, string text, PageRequest page, CancellationToken token) => Run("Catalog.TypeLookup", async ct =>
    {
        if (!Enum.IsDefined(section) || text is null || text.Length > 300 ||
            (section == DocumentTypeLookupSection.All ? parentId is not null : parentId is null or <= 0)) throw new ArgumentException("Invalid type lookup context.");
        var result = await TypeLookups.ReadTypeLookupAsync(section, parentId, text, page, ct).ConfigureAwait(false);
        ValidateTypeNames(result.Items, page.Size); return result;
    }, token);
    /// <summary>Восстанавливает связанный тип в основном справочнике без фильтра, не перебирая все страницы названий.</summary>
    public Task<int?> LocateTypeLookupAsync(int id, CancellationToken token) => Run("Catalog.LocateType", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); var offset = await TypeLookups.LocateTypeLookupAsync(id, ct).ConfigureAwait(false);
        if (offset is { } value && (value < 0 || value % 100 != 0)) throw new InvalidDataException("Invalid type page offset."); return offset;
    }, token);
    /// <summary>Разрешает только видимую страницу выбранных имён; неизвестные идентификаторы не удаляются из черновика автоматически.</summary>
    public Task<IReadOnlyList<LookupEntry>> TypeNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => Run("Catalog.TypeNames", async ct =>
    {
        if (ids is null || ids.Count > 100 || ids.Any(x => x <= 0) || ids.Distinct().Count() != ids.Count) throw new ArgumentException("Invalid type identity page.");
        var captured = ids.ToArray(); if (captured.Length == 0) return Array.Empty<LookupEntry>();
        var result = await TypeLookups.ReadTypeNamesAsync(captured, ct).ConfigureAwait(false); ValidateTypeNames(result, captured.Length);
        if (result.Any(x => !captured.Contains(x.Id))) throw new InvalidDataException("Unexpected type identity."); return result;
    }, token);
    private ITypeLookupReader TypeLookups => lookups as ITypeLookupReader ?? throw new NotSupportedException("Type directory unavailable.");
    /// <summary>Выдаёт непосредственных потомков и синонимы одного зафиксированного родителя в пределах единого срока обращения к зависимости.</summary>
    /// <remarks>Reads are sequential for adapters owning one connection; the caller sees both pages only after validation.
    /// This is an independently consistent directory observation, not a database transaction snapshot.</remarks>
    public Task<(LookupPage Children, LookupPage Similar, bool HasChildren)> TypeRelatedAsync(int id, PageRequest children, PageRequest similar, CancellationToken token) => Run("Catalog.TypeRelated", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var child = await TypeLookups.ReadTypeLookupAsync(DocumentTypeLookupSection.Children, id, "", children, ct).ConfigureAwait(false);
        ValidateTypeNames(child.Items, children.Size);
        var synonyms = await TypeLookups.ReadTypeLookupAsync(DocumentTypeLookupSection.Similar, id, "", similar, ct).ConfigureAwait(false);
        ValidateTypeNames(synonyms.Items, similar.Size);
        bool hasChildren = await TypeLookups.HasTypeChildrenAsync(id, ct).ConfigureAwait(false); return (child, synonyms, hasChildren);
    }, token);
    /// <summary>Отклоняет некорректные имена поставщика до их превращения в доступные для выбора элементы интерфейса.</summary>
    private static void ValidateTypeNames(IReadOnlyList<LookupEntry> items, int limit)
    { if (items.Count > limit || items.Select(x => x.Id).Distinct().Count() != items.Count || items.Any(x => x.Id <= 0 || string.IsNullOrEmpty(x.Caption))) throw new InvalidDataException("Invalid type directory page."); }
    /// <summary>Выполняет отдельно подтверждённый неизменный запрос совместного доступа, не передавая работу или владение.</summary>
    public Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request, CancellationToken token) => Run("Catalog.Share", ct =>
    {
        ValidateContext(request.Path, request.Preferences);
        if (request.RecipientId <= 0 || request.Path.TypeId is null || request.Path.PersonId is null && request.Preferences.CurrentOrganizationId is null)
            throw new ArgumentException("Выберите папку конкретного типа и лица и сотрудника-получателя.");
        return shares.ShareAsync(request, ct);
    }, token);
    private static void ValidateContext(CatalogPath path, CatalogPreferences preferences)
    { ArgumentNullException.ThrowIfNull(path); ArgumentNullException.ThrowIfNull(preferences); if (!preferences.Accepts(path)) throw new ArgumentException("Путь не соответствует текущей группировке каталога."); }
    private static void ValidatePage(CatalogDocumentPage result, PageRequest page)
    { if (result.Items.Count > page.Size || result.Items.Any(x => x.DocumentId <= 0) || result.Items.Select(x => x.DocumentId).Distinct().Count() != result.Items.Count) throw new InvalidDataException("Invalid catalog document page."); }
    /// <summary>Управляет только сроком обращения к зависимости; срок жизни вызывающей стороны и ошибки поставщика остаются наблюдаемыми.</summary>
    private async Task<T> Run<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var timer = new CancellationTokenSource(deadline); using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = reader.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Catalog operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Catalog deadline exceeded."); }
        catch (Exception error) { logger.LogError(error, "Catalog operation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Catalog operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
