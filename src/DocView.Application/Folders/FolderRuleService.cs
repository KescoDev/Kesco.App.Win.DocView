using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Операции создания, чтения, изменения и удаления правил папки и ручной сортировки, запускаемые тремя окнами правил.</summary>
/// <remarks>Callable on any context, without WPF. Each call owns a finite cancellation deadline and is awaited
/// by the presentation queue. Save never applies. Apply supplies exact transitions only when the underlying
/// operation can prove them; original server acknowledgements require refresh instead of guessed history.
/// No retry after writes, including unknown transport/commit outcomes. Providers own original boundaries.</remarks>
public sealed class FolderRuleService(IFolderRuleReader reader, IFolderRuleWriter writer,
    IFolderRuleApplication application, ILogger<FolderRuleService> logger, TimeSpan? timeout = null)
{
    /// <summary>Верхний предел, общий с историей рабочих наборов; превышение отклоняет действие, а не обрезает его.</summary>
    public const int MaximumMatches = 1000;
    private readonly TimeSpan deadline = timeout ?? TimeSpan.FromSeconds(30);

    /// <summary>Загружает страницу и проверяет идентификаторы поставщика до передачи редактору.</summary>
    public Task<FolderRulePage?> ReadAsync(WorkFolderKey destination, PageRequest page, CancellationToken token)
    {
        RequireDestination(destination);
        return RunAsync("Read", async ct =>
        {
            var result = await reader.ReadAsync(destination, page, ct).ConfigureAwait(false);
            if (result is null) return null;
            if (result.Items.Count > page.Size || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count)
                throw new InvalidDataException("Invalid folder rule page.");
            foreach (var rule in result.Items) ValidateSnapshot(rule, destination);
            return result;
        }, token);
    }

    /// <summary>Нормализует только имя правила; сохраняет исходную строку сообщения и версию для проверки одновременных изменений.</summary>
    public Task<FolderRuleWriteResult> SaveAsync(WorkFolderKey destination, FolderRuleDefinition definition,
        FolderRuleSnapshot? original, CancellationToken token)
    {
        RequireDestination(destination); definition.Validate();
        if (original is not null) ValidateSnapshot(original, destination);
        var captured = definition with { Name = definition.Name.Trim() };
        return RunAsync("Save", async ct =>
        {
            var result = await writer.SaveAsync(destination, captured, original, ct).ConfigureAwait(false);
            if (result.Outcome is FolderRuleOutcome.Completed or FolderRuleOutcome.Unchanged)
            {
                if (result.Rule is null) throw new InvalidDataException("Missing saved rule receipt.");
                ValidateSnapshot(result.Rule, destination);
                if (result.Rule.Definition != captured || original is not null && result.Rule.Id != original.Id)
                    throw new InvalidDataException("Saved rule receipt differs from requested state.");
            }
            return result;
        }, token);
    }

    /// <summary>Фиксирует ограниченный выбор одной папки перед отдельными удалениями в исходном порядке.</summary>
    public Task<FolderRuleDeleteResult> DeleteAsync(IReadOnlyList<FolderRuleSnapshot> originals, CancellationToken token)
    {
        var captured = originals.ToArray();
        if (captured.Length is 0 or > 200 || captured.Select(x => x.Id).Distinct().Count() != captured.Length)
            throw new ArgumentException("Выберите от 1 до 200 разных правил.");
        foreach (var rule in captured) ValidateSnapshot(rule, captured[0].Destination);
        return RunAsync("Delete", async ct =>
        {
            var result = await writer.DeleteRulesAsync(captured, ct).ConfigureAwait(false);
            if (result.Outcome == FolderRuleOutcome.Completed && result.Deleted != captured.Length)
                throw new InvalidDataException("Incomplete rule deletion receipt.");
            return result;
        }, token);
    }

    /// <summary>Предварительный просмотр чтением в зафиксированной области; результаты ориентировочные до повторной проверки всего состояния при применении.</summary>
    public Task<FolderRulePreview> PreviewAsync(FolderRuleApplyRequest request, CancellationToken token)
    {
        request.Validate();
        return RunAsync("Preview", async ct =>
        {
            var result = await application.PreviewAsync(request, ct).ConfigureAwait(false);
            if (result.Matched is < 0 or > MaximumMatches || result.WouldAdd < 0 || result.WouldRemoveRoot < 0 ||
                result.WouldAdd > result.Matched || result.WouldRemoveRoot > result.Matched || result.Sample?.Count > 100 ||
                result.Sample?.Count > result.Matched || result.Sample?.Any(x => x <= 0) == true ||
                result.Sample?.Distinct().Count() != result.Sample?.Count)
                throw new InvalidDataException("Invalid rule preview.");
            return result;
        }, token);
    }

    /// <summary>Применяет однократно; проверяет точное подтверждение либо явный ответ без выдуманных переходов и количества.</summary>
    public Task<FolderRuleApplyResult> ApplyAsync(FolderRuleApplyRequest request, CancellationToken token)
    {
        request.Validate();
        return RunAsync("Apply", async ct =>
        {
            var result = await application.ApplyAsync(request, ct).ConfigureAwait(false);
            if (result.Outcome == FolderRuleOutcome.AppliedWithoutTransitionReceipt && (result.Receipt is not null || result.Matched != 0))
                throw new InvalidDataException("Unproven rule application transitions.");
            if (result.Outcome == FolderRuleOutcome.Completed)
            {
                var receipt = result.Receipt ?? throw new InvalidDataException("Missing rule application receipt.");
                if (result.Matched is < 0 or > MaximumMatches || receipt.ReadDocuments != 0 ||
                    receipt.Changes.Count > 10000 || receipt.Added != receipt.Changes.Count(x => x.Present) ||
                    receipt.Removed != receipt.Changes.Count(x => !x.Present) ||
                    receipt.Changes.Select(x => (x.DocumentId, x.Folder)).Distinct().Count() != receipt.Changes.Count)
                    throw new InvalidDataException("Invalid rule application receipt.");
                foreach (var change in receipt.Changes)
                    if (change.DocumentId <= 0 || change.Folder.EmployeeId != request.Source.EmployeeId ||
                        (change.Present ? change.Folder != request.Rule.Destination :
                            request.Source.FolderId is not null || change.Folder.FolderId is not null))
                        throw new InvalidDataException("Rule receipt escaped captured scope.");
            }
            return result;
        }, token);
    }

    private static void RequireDestination(WorkFolderKey destination)
    { if (destination.FolderId is null) throw new ArgumentException("Правила доступны только для папки, не для корня."); }
    private static void ValidateSnapshot(FolderRuleSnapshot rule, WorkFolderKey destination)
    {
        RequireDestination(destination);
        if (rule.Id <= 0 || rule.Destination != destination) throw new InvalidDataException("Invalid rule identity.");
        rule.Definition.Validate();
    }
    /// <summary>Наблюдает отмену и ошибки, безопасно записывая только тип; отменённая квитанция после фиксации не превращается в повторную попытку.</summary>
    private async Task<T> RunAsync<T>(string action, Func<CancellationToken, Task<T>> operation, CancellationToken token)
    {
        using var limit = new DocView.Application.DatabaseAwareDeadline(deadline);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "FolderRule." + action,
            ["Provider"] = reader.GetType().Name
        });
        var elapsed = Stopwatch.StartNew(); string outcome = "Failed";
        logger.LogInformation("Folder rule operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await operation(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (limit.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Операция правил превысила время ожидания."); }
        catch (FolderRuleException error)
        {
            logger.LogWarning("Folder rule outcome unconfirmed: {MayHaveChangedRules}; verified deletions {VerifiedDeleted}", error.MayHaveChangedRules, error.VerifiedDeleted);
            throw;
        }
        catch (Exception error) { logger.LogError(error, "Folder rule operation failed: {ErrorType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Folder rule operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, elapsed.ElapsedMilliseconds); }
    }
}
