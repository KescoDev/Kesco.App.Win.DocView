using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Предметное направление, выбранное в прежнем выборе типа новой формы, независимое от направления связи.</summary>
public enum ElectronicFormDirection
{
    /// <summary>Контекст типа и текущего лица не требует классификации на входящее и исходящее.</summary>
    None,
    /// <summary>Текущее лицо получает документ.</summary>
    Incoming,
    /// <summary>Текущее лицо выдаёт документ.</summary>
    Outgoing
}

/// <summary>Разрешённый именованный тип формы; его поля и сохранение принадлежат серверному приложению.</summary>
public sealed record ElectronicFormType(int TypeId, string Caption, string UrlTemplate, bool RequiresDirection, int ActorId);

/// <summary>Одна ограниченная страница типов форм; null от интерфейса означает недоступность входа или полномочий текущего лица.</summary>
public sealed record ElectronicFormTypePage(IReadOnlyList<ElectronicFormType> Items, bool HasMore);

/// <summary>Видимый договор обслуживания, допустимый для зафиксированного исходного документа; не произвольная идентичность типа или URL.</summary>
public sealed record ElectronicFormContract(int DocumentId, string Caption);

/// <summary>Одна страница видимых договоров и настроенный шаблон дочернего редактора, код URLs 14.</summary>
public sealed record ElectronicFormContractPage(IReadOnlyList<ElectronicFormContract> Items, bool HasMore, string UrlTemplate);

/// <summary>Интерфейс чтения справочника и передачи серверу; не вставляет новый документ и подставную форму.</summary>
/// <remarks>Providers enforce login, form-type eligibility, current-person existence and exact source context.
/// All pages are bounded in SQL before materialization. Child contracts must be visible and connected to the
/// source through the legacy auto-payment basis type predicate. Caller owns cancellation and returned tasks.</remarks>
public interface IElectronicFormCreationReader
{
    /// <summary>Читает именованные типы с НаличиеФормы&gt;0 в порядке названия и идентификатора для текущего разрешённого контекста создания.</summary>
    Task<ElectronicFormTypePage?> ReadTypesAsync(int? currentPersonId, PageRequest page, CancellationToken token);
    /// <summary>Повторно проверяет выбранный допустимый тип и текущее лицо независимо от старой страницы выбора.</summary>
    Task<ElectronicFormType?> ReadTypeAsync(int typeId, int? currentPersonId, CancellationToken token);
    /// <summary>Возвращает null при недоступности точного исходного документа; скрытые договоры не становятся вариантами выбора.</summary>
    Task<ElectronicFormContractPage?> ReadContractsAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken token);
    /// <summary>Повторно проверяет текущую разрешённую связь выбранного договора до открытия дочернего редактора.</summary>
    Task<ElectronicFormContract?> ReadContractAsync(DocumentReadContext context, int documentId, int contractId, CancellationToken token);
}

/// <summary>Неизменная навигация нового типа без выдуманного идентификатора существующего документа.</summary>
public sealed record NewElectronicFormNavigation(ElectronicFormType Type, int? CurrentPersonId,
    ElectronicFormDirection Direction, bool IsMainWindow, IReadOnlySet<string> AllowedOrigins);

/// <summary>Неизменная навигация дочернего редактора с независимо перепроверенными идентификаторами источника и договора.</summary>
public sealed record ChildElectronicFormNavigation(int DocumentId, int ContractId, string UrlTemplate, IReadOnlySet<string> AllowedOrigins);

/// <summary>Чистое построение HTTP(S) URI вне слоя приложения; без переходов и сохранения.</summary>
public interface IElectronicFormCreationPolicy
{
    /// <summary>Строит параметры currentperson, docDir и docview без выдуманного идентификатора документа.</summary>
    Uri Resolve(NewElectronicFormNavigation navigation);
    /// <summary>Задаёт точные раздельные параметры docid и contractid; исключает прежние неоднозначные замены id.</summary>
    Uri Resolve(ChildElectronicFormNavigation navigation);
}

/// <summary>Результат клиентской передачи; запущенный редактор не означает подтверждённое изменение БД.</summary>
public enum ElectronicFormCreationAction
{
    /// <summary>Текущие метаданные разрешают переход к настроенному серверному редактору без утверждения о сохранении.</summary>
    LaunchEditor,
    /// <summary>Несколько договоров требуют явного выбора пользователя.</summary>
    ChooseContract,
    /// <summary>Полномочия создания или источника недоступны.</summary>
    Denied,
    /// <summary>Источник или выбранная связь изменились; устаревший редактор не запускается.</summary>
    Conflict,
    /// <summary>С источником не связан ни один видимый допустимый договор обслуживания.</summary>
    NoContract
}

/// <summary>Зафиксированная передача или явные данные выбора, без ложной квитанции сохранения.</summary>
public sealed record ElectronicFormCreationPlan(ElectronicFormCreationAction Action, Uri? Address = null,
    ElectronicFormContractPage? Contracts = null, int? ContractId = null);

/// <summary>Подготовка On_AddDocData и дочерней формы; фактическое сохранение нового документа принадлежит серверному контракту сохранения.</summary>
/// <remarks>Finite 15-second read operations, no UI context, no writes/retries, structured IDs/timing without URI or
/// personal text. New-type and child requests remain distinct. Multiple service contracts require explicit selection
/// (DIV-079). Rechecks narrow stale-launch races; the external editor must independently reauthorize at save time.
/// Production editor URLs remain a deferred integration gate and cannot be replaced with fabricated local forms.</remarks>
public sealed class ElectronicFormCreationService(IElectronicFormCreationReader reader, DocumentPropertyService properties,
    IElectronicFormCreationPolicy policy, ILogger<ElectronicFormCreationService> logger)
{
    /// <summary>Загружает видимую страницу выбора без открытия редактора и записи недавнего использования.</summary>
    public Task<ElectronicFormTypePage?> ReadTypesAsync(int? currentPersonId, PageRequest page, CancellationToken token) =>
        Run("EForm.Types", null, async ct =>
        {
            Person(currentPersonId); Page(page); var result = await reader.ReadTypesAsync(currentPersonId, page, ct).ConfigureAwait(false);
            if (result is not null)
            {
                if (result.Items.Count > page.Size || result.Items.Select(x => x.TypeId).Distinct().Count() != result.Items.Count ||
                    result.HasMore && result.Items.Count == 0) throw new InvalidDataException("Invalid form type page.");
                foreach (var item in result.Items) Type(item);
            }
            return result;
        }, token);

    /// <summary>Повторно проверяет полномочия выбранного типа формы; не создаёт фиктивный DocumentId=0 и не считает открытие сохранением.</summary>
    public Task<ElectronicFormCreationPlan> PrepareNewAsync(int typeId, int? currentPersonId, ElectronicFormDirection direction,
        bool mainWindow, IReadOnlySet<string> origins, CancellationToken token) => Run<ElectronicFormCreationPlan>("EForm.NewEditor", null, async ct =>
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(typeId); Person(currentPersonId);
            if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
            var type = await reader.ReadTypeAsync(typeId, currentPersonId, ct).ConfigureAwait(false);
            if (type is null) return new(ElectronicFormCreationAction.Denied); Type(type);
            if (type.TypeId != typeId) throw new InvalidDataException("Wrong form type identity.");
            if ((type.RequiresDirection || currentPersonId is not null) && direction == ElectronicFormDirection.None)
                throw new DocumentContentException("Выберите входящий или исходящий документ.");
            var address = policy.Resolve(new NewElectronicFormNavigation(type, currentPersonId, direction, mainWindow, origins));
            var current = await reader.ReadTypeAsync(typeId, currentPersonId, ct).ConfigureAwait(false);
            if (current is null) return new(ElectronicFormCreationAction.Denied);
            if (type != current) return new(ElectronicFormCreationAction.Conflict);
            return new(ElectronicFormCreationAction.LaunchEditor, address);
        }, token);

    /// <summary>Загружает только видимые договоры обслуживания для всё ещё разрешённого источника; следующую страницу видимой области задаёт владелец.</summary>
    public Task<ElectronicFormContractPage?> ReadContractsAsync(DocumentReadContext context, int documentId, PageRequest page,
        CancellationToken token) => Run("EForm.Contracts", documentId, async ct =>
        {
            Page(page); var original = await properties.ReadAsync(context, documentId, ct).ConfigureAwait(false);
            if (original is null || original.AllowedFields != DocumentPropertyFields.All) return null;
            var result = await reader.ReadContractsAsync(context, documentId, page, ct).ConfigureAwait(false);
            if (result is not null) Contracts(result, page.Size); return result;
        }, token);

    /// <summary>Выбирает единственный договор либо требует явного выбора, затем повторно проверяет точные источник и договор до передачи URI.</summary>
    public Task<ElectronicFormCreationPlan> PrepareChildAsync(DocumentReadContext context, int documentId, int? contractId,
        IReadOnlySet<string> origins, CancellationToken token) => Run<ElectronicFormCreationPlan>("EForm.ChildEditor", documentId, async ct =>
        {
            if (contractId is <= 0) throw new ArgumentOutOfRangeException(nameof(contractId));
            var original = await properties.ReadAsync(context, documentId, ct).ConfigureAwait(false);
            if (original is null || original.AllowedFields != DocumentPropertyFields.All) return new(ElectronicFormCreationAction.Denied);
            var page = await reader.ReadContractsAsync(context, documentId, new(0, 100), ct).ConfigureAwait(false);
            if (page is null) return new(ElectronicFormCreationAction.Denied); Contracts(page, 100);
            if (contractId is null)
            {
                if (page.Items.Count == 0) return new(ElectronicFormCreationAction.NoContract);
                if (page.Items.Count != 1 || page.HasMore) return new(ElectronicFormCreationAction.ChooseContract, Contracts: page);
                contractId = page.Items[0].DocumentId;
            }
            var chosen = await reader.ReadContractAsync(context, documentId, contractId.Value, ct).ConfigureAwait(false);
            if (chosen is null) return new(ElectronicFormCreationAction.Conflict);
            Contract(chosen); if (chosen.DocumentId != contractId) throw new InvalidDataException("Wrong contract identity.");
            var address = policy.Resolve(new ChildElectronicFormNavigation(documentId, chosen.DocumentId, page.UrlTemplate, origins));
            var current = await properties.ReadAsync(context, documentId, ct).ConfigureAwait(false);
            if (current is null || current.AllowedFields != DocumentPropertyFields.All) return new(ElectronicFormCreationAction.Denied);
            if (!original.HasSameRevision(current)) return new(ElectronicFormCreationAction.Conflict);
            if (await reader.ReadContractAsync(context, documentId, chosen.DocumentId, ct).ConfigureAwait(false) is null)
                return new(ElectronicFormCreationAction.Conflict);
            return new(ElectronicFormCreationAction.LaunchEditor, address, ContractId: chosen.DocumentId);
        }, token);

    private static void Person(int? personId) { if (personId is <= 0) throw new ArgumentOutOfRangeException(nameof(personId)); }
    private static void Page(PageRequest page) { if (page.Size > 100) throw new ArgumentOutOfRangeException(nameof(page)); }
    private static void Type(ElectronicFormType type)
    {
        if (type.TypeId <= 0 || type.ActorId <= 0 || type.Caption is null || type.Caption.Length > 512 ||
            type.UrlTemplate is null || type.UrlTemplate.Length > 2048) throw new InvalidDataException("Invalid form type.");
    }
    private static void Contract(ElectronicFormContract item)
    { if (item.DocumentId <= 0 || item.Caption is null || item.Caption.Length > 512) throw new InvalidDataException("Invalid contract."); }
    private static void Contracts(ElectronicFormContractPage page, int size)
    {
        if (page.Items.Count > size || page.Items.Select(x => x.DocumentId).Distinct().Count() != page.Items.Count ||
            page.HasMore && page.Items.Count == 0 || page.UrlTemplate is null || page.UrlTemplate.Length > 2048)
            throw new InvalidDataException("Invalid contract page.");
        foreach (var item in page.Items) Contract(item);
    }
    private async Task<T> Run<T>(string operation, int? documentId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (documentId is <= 0) throw new ArgumentOutOfRangeException(nameof(documentId));
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(15));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = operation,
            ["DocumentId"] = documentId,
            ["Provider"] = reader.GetType().Name
        });
        logger.LogInformation("Electronic form handoff started");
        try
        {
            var result = await action(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested();
            outcome = result is ElectronicFormCreationPlan plan ? plan.Action.ToString() : result is null ? "Unavailable" : "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Время подготовки электронной формы истекло."); }
        catch (DocumentContentException) { outcome = "UnavailableConfiguration"; throw; }
        catch (Exception error)
        {
            logger.LogWarning("Electronic form handoff failed: {ExceptionType}", error.GetType().Name);
            throw new DocumentContentException("Не удалось подготовить электронную форму.");
        }
        finally { logger.LogInformation("Electronic form handoff ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
