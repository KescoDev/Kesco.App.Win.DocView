using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Контракт поставщика общего поддерева, независимых прав документов и записи принадлежности в заданной области.</summary>
/// <remarks>Every method rechecks the actual principal. Original writes can retain a partial prefix; they preserve
/// archive data and return observed post-trigger changes only on complete success. Caller owns Task;
/// implementations honor cancellation and never retry an unknown commit or bypass a writable view.</remarks>
public interface ISharedFolderStore
{
    /// <summary>Возвращает не более 10000 уникальных папок с действующим наследуемым доступом, без корней владельцев.</summary>
    Task<IReadOnlyList<SharedFolder>> ReadFoldersAsync(CancellationToken token);
    /// <summary>Возвращает ограниченную страницу либо null, если зафиксированная общая папка больше не разрешена.</summary>
    Task<DocumentPage?> ReadDocumentsAsync(SharedFolderKey folder, PageRequest page, CancellationToken token);
    /// <summary>Возвращает метаданные, пока разрешение, принадлежность и независимые права документа действуют одновременно.</summary>
    Task<DocumentDetails?> ReadDocumentAsync(SharedFolderKey folder, int documentId, CancellationToken token);
    /// <summary>Меняет принадлежность только зафиксированной папке с текущим FullAccess; null отклоняет действие целиком.</summary>
    Task<WorkBatchReceipt?> ChangeMembershipsAsync(SharedFolderKey folder, IReadOnlyList<WorkMembershipChange> changes, CancellationToken token);
}

/// <summary>Интерфейс прямых разрешений фактического владельца. Возможностей общего доступа или замещения недостаточно для управления разрешениями.</summary>
public interface ISharedGrantStore
{
    /// <summary>Возвращает прямые разрешения только фактическому владельцу либо null при недоступности папки или пользователя.</summary>
    Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder, CancellationToken token);
    /// <summary>Предварительно проверяет зафиксированный набор, выполняет исходные отдельные команды и возвращает проверенный полный снимок владельца.</summary>
    /// <remarks>Preflight does not promise atomic authorization. Later faults can retain a confirmed prefix;
    /// implementations report it safely and never retry or claim whole-set rollback.</remarks>
    Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder, IReadOnlyList<SharedGrantEdit> edits, CancellationToken token);
}

/// <summary>Безопасная ошибка зависимости общего доступа; представление сверяет неопределённые записи без повторения.</summary>
public sealed class SharedFolderException(string reference, bool mayHaveCommitted = false, int confirmedCount = 0)
    : Exception("Не удалось выполнить операцию общего доступа. Обновите данные.")
{
    /// <summary>Непрозрачная ссылка для безопасной диагностики, без SQL, учётных данных и имён сотрудников.</summary>
    public string DiagnosticReference { get; } = reference;
    /// <summary>Исходная отдельная отправка уже могла иметь последствия; отмена не подтверждает откат.</summary>
    public bool MayHaveCommitted { get; } = mayHaveCommitted;
    /// <summary>Число независимо проверенных исходных команд начальной части зафиксированного ввода, без данных сотрудников.</summary>
    public int ConfirmedCount { get; } = confirmedCount is >= 0 and <= 100 ? confirmedCount : throw new ArgumentOutOfRangeException(nameof(confirmedCount));
}

/// <summary>Независимые от БД просмотр, разрешения владельца и запись только общих папок, вызываемые контроллерами MVVM.</summary>
/// <remarks>No UI context is required. One finite deadline per call; cancellation propagates to the provider.
/// Read results reject late cancellation, confirmed writes survive it. No implicit retries. Presentation owns
/// operation ordering and tasks; the provider owns connections/transactions and current authorization.</remarks>
public sealed class SharedFolderService(ISharedFolderStore folders, ISharedGrantStore grants,
    ILogger<SharedFolderService> logger, TimeSpan? timeout = null)
{
    /// <summary>Читает и проверяет ограниченное наследуемое дерево без создания неразрешённых отсутствующих родителей.</summary>
    public Task<IReadOnlyList<SharedFolder>> ReadFoldersAsync(CancellationToken token) => RunAsync("Folders", async ct =>
    {
        var rows = (await folders.ReadFoldersAsync(ct).ConfigureAwait(false)).ToArray(); ct.ThrowIfCancellationRequested();
        if (rows.Length > 10000 || rows.Select(x => x.Key).Distinct().Count() != rows.Length || rows.Any(x => !Enum.IsDefined(x.Access))) throw new InvalidDataException("Invalid shared navigation.");
        var byKey = rows.ToDictionary(x => x.Key); var complete = new HashSet<SharedFolderKey>();
        foreach (var row in rows)
        {
            var path = new HashSet<SharedFolderKey>(); var current = row;
            while (!complete.Contains(current.Key))
            {
                if (!path.Add(current.Key)) throw new InvalidDataException("Shared hierarchy cycle.");
                if (current.ParentId is not { } parent) break;
                if (!byKey.TryGetValue(new(current.Key.OwnerId, parent), out current!)) throw new InvalidDataException("Missing shared parent.");
            }
            complete.UnionWith(path);
        }
        return (IReadOnlyList<SharedFolder>)Array.AsReadOnly(rows);
    }, token);

    /// <summary>Загружает только одну страницу; не создаёт всю папку неявно и не отмечает сообщения.</summary>
    public Task<DocumentPage?> ReadDocumentsAsync(SharedFolderKey folder, PageRequest page, CancellationToken token) => RunAsync("Documents", async ct =>
    {
        var result = await folders.ReadDocumentsAsync(folder, page, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result is not null && (result.Items.Count > page.Size || result.Items.Any(x => x.WorkItemId <= 0 || x.DocumentId <= 0) || result.Items.Select(x => x.WorkItemId).Distinct().Count() != result.Items.Count)) throw new InvalidDataException("Invalid shared page.");
        return result;
    }, token);

    /// <summary>Читает текущую видимую карточку метаданных перед запуском независимо защищённых изображений и сообщений.</summary>
    public Task<DocumentDetails?> ReadDocumentAsync(SharedFolderKey folder, int documentId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        return RunAsync("Card", async ct => { var row = await folders.ReadDocumentAsync(folder, documentId, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested(); if (row is not null && row.DocumentId != documentId) throw new InvalidDataException("Wrong shared card."); return row; }, token);
    }

    /// <summary>Меняет не более 100 принадлежностей исходными независимыми командами; неопределённые последствия требуют сверки.</summary>
    public Task<WorkBatchReceipt?> ChangeAsync(SharedFolderKey folder, IReadOnlyList<WorkMembershipChange> changes, CancellationToken token)
    {
        var captured = changes.ToArray();
        if (captured.Length is < 1 or > 100 || captured.Any(x => x.DocumentId <= 0 || x.Folder != folder.Membership) || captured.Select(x => x.DocumentId).Distinct().Count() != captured.Length) throw new ArgumentException("Invalid shared membership scope.", nameof(changes));
        return RunAsync("Membership", async ct =>
        {
            var receipt = await folders.ChangeMembershipsAsync(folder, captured, ct).ConfigureAwait(false);
            if (receipt is not null && (receipt.ReadDocuments != 0 || receipt.Added != receipt.Changes.Count(x => x.Present) || receipt.Removed != receipt.Changes.Count(x => !x.Present) || receipt.Changes.Count > captured.Length ||
                receipt.Changes.Any(x => !captured.Contains(x)) || receipt.Changes.Select(x => x.DocumentId).Distinct().Count() != receipt.Changes.Count)) throw new InvalidDataException("Invalid shared write receipt.");
            return receipt;
        }, token);
    }

    /// <summary>Читает прямые клиентские разрешения только для управления некорневой папкой фактическим владельцем.</summary>
    public Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder, CancellationToken token)
    {
        NonRoot(folder); return RunAsync("Grants", async ct => { var result = await grants.ReadGrantsAsync(folder, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested(); if (result is not null) ValidateGrants(folder, result); return result; }, token);
    }

    /// <summary>Применяет зафиксированные непосредственные отдельные разрешения, сохраняя черновик и частичные подтверждения при ошибке и отмене.</summary>
    public Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder, IReadOnlyList<SharedGrantEdit> edits, CancellationToken token)
    {
        NonRoot(folder); var captured = edits.ToArray();
        if (captured.Length is < 1 or > 100 || captured.Select(x => x.RecipientId).Distinct().Count() != captured.Length || captured.Any(x => x.RecipientId <= 0 || x.Access is { } a && !Enum.IsDefined(a) || x.Original is null && x.Access is null || x.Original is { } o && (o.Folder != folder || o.RecipientId != x.RecipientId))) throw new ArgumentException("Invalid grant edits.", nameof(edits));
        foreach (var original in captured.Where(x => x.Original is not null)) ValidateGrants(folder, [original.Original!]);
        return RunAsync("EditGrants", async ct =>
        {
            var result = await grants.EditGrantsAsync(folder, captured, ct).ConfigureAwait(false);
            if (!Enum.IsDefined(result.Outcome)) throw new InvalidDataException("Invalid grant outcome."); ValidateGrants(folder, result.Grants);
            if (result.Outcome is SharedGrantOutcome.Completed or SharedGrantOutcome.Unchanged)
                foreach (var edit in captured) { var row = result.Grants.SingleOrDefault(x => x.RecipientId == edit.RecipientId); if (edit.Access is null ? row is not null : row?.Access != edit.Access) throw new InvalidDataException("Unconfirmed grant intent."); }
            return result;
        }, token);
    }

    private static void NonRoot(WorkFolderKey folder) { if (folder.FolderId is null) throw new ArgumentException("Cannot share a root.", nameof(folder)); }
    private static void ValidateGrants(WorkFolderKey folder, IReadOnlyList<SharedFolderGrant> rows)
    { if (rows.Count > 10000 || rows.Any(x => x.Id <= 0 || x.RecipientId <= 0 || x.Folder != folder || !Enum.IsDefined(x.Access)) || rows.Select(x => x.Id).Distinct().Count() != rows.Count || rows.Select(x => x.RecipientId).Distinct().Count() != rows.Count) throw new InvalidDataException("Invalid grant snapshot."); }
    /// <summary>Управляет сроком и наблюдает только безопасные типы исключений; внутренние сведения поставщика не попадают в рабочий журнал.</summary>
    private async Task<T> RunAsync<T>(string action, Func<CancellationToken, Task<T>> operation, CancellationToken token)
    {
        using var deadline = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(30)); using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var watch = Stopwatch.StartNew(); using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "SharedFolder." + action, ["Provider"] = folders.GetType().Name });
        logger.LogInformation("Shared folder operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await operation(linked.Token).ConfigureAwait(false); logger.LogInformation("Shared folder operation completed"); return result; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !token.IsCancellationRequested)
        { logger.LogWarning("Shared folder dependency deadline exceeded"); throw new TimeoutException("Превышено время операции общего доступа."); }
        catch (OperationCanceledException) { logger.LogInformation("Shared folder operation cancelled"); throw; }
        catch (Exception error) { logger.LogError(error, "Shared folder operation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Shared folder operation ended; elapsed {ElapsedMs} ms", watch.ElapsedMilliseconds); }
    }
}
