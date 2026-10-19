using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Операции управления списками для контроллеров управления, редактирования и составления сообщения.</summary>
/// <remarks>No UI affinity. Caller owns each task. A cancellable 30-second deadline bounds each provider call;
/// committed write receipts survive late cancellation. No retry or logging of names/recipients.
/// The provider owns authorization, transaction boundaries and localized mapping.</remarks>
public sealed class MailingListService(IMailingListStore store, ILogger<MailingListService> logger, TimeSpan? timeout = null)
{
    /// <summary>Загружает страницу видимых списков без чтения участников каждого списка.</summary>
    public async Task<SelectionPage<MailingListSummary>> ListAsync(PageRequest page, bool byAuthor, CancellationToken token)
    {
        var result=await RunAsync("List", ct=>store.ListAsync(page,byAuthor,ct),token).ConfigureAwait(false);
        ValidatePage(result,page,x=>x.Id);
        if(result.Items.Any(x=>string.IsNullOrEmpty(x.Name)))throw new InvalidDataException("Invalid mailing list name.");
        return result;
    }
    /// <summary>Загружает содержимое для просмотра и правки; null сообщает об удалении или отзыве видимости.</summary>
    public async Task<MailingListDetails?> GetAsync(int id,CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var result=await RunAsync("Get",ct=>store.GetAsync(id,ct),token).ConfigureAwait(false);
        if(result is null)return null;
        if(result.List.Id!=id || result.Members.Count>10000 || result.SharedWith.Count>10000)
            throw new InvalidDataException("Invalid mailing list details.");
        ValidateEmployees(result.Members);ValidateEmployees(result.SharedWith);return result;
    }
    /// <summary>Ограничивает поисковый ввод и размер результата; пустой запрос открывает просмотр, а не весь справочник.</summary>
    public async Task<SelectionPage<MessageEmployee>> SearchAsync(string query,PageRequest page,CancellationToken token)
    {
        if(query.Length>200)throw new ArgumentException("Поисковая строка слишком длинная.",nameof(query));
        var result=await RunAsync("Employees",ct=>store.SearchEmployeesAsync(query,page,ct),token).ConfigureAwait(false);
        ValidatePage(result,page,x=>x.Id);ValidateEmployees(result.Items);return result;
    }
    /// <summary>Проверяет и фиксирует пользовательский ввод до атомарного создания или замены имени и участников собственного списка.</summary>
    public async Task<int?> SaveAsync(int? id,string name,IEnumerable<int> members,CancellationToken token)
    {
        if(id.HasValue)ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id.Value);
        MailingListRules.ValidateName(name);var captured=MailingListRules.CaptureEmployees(members,false);
        var result=await RunAsync("Save",ct=>store.SaveAsync(id,name,captured,ct),token).ConfigureAwait(false);
        if(result is <=0 || (result.HasValue && id.HasValue && result!=id))throw new InvalidDataException("Invalid mailing list receipt.");
        return result;
    }
    /// <summary>Заменяет только общий доступ; пустой набор снимает все разрешения, не меняя список участников.</summary>
    public Task<bool> ShareAsync(int id,IEnumerable<int> employees,CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);var captured=MailingListRules.CaptureEmployees(employees,true);
        return RunAsync("Share",ct=>store.ShareAsync(id,captured,ct),token);
    }
    /// <summary>Удаляет зафиксированный собственный список после подтверждения; false означает потерю доступности или возможности записи.</summary>
    public Task<bool> DeleteAsync(int id,CancellationToken token)
    {ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);return RunAsync("Delete",ct=>store.DeleteAsync(id,ct),token);}

    private static void ValidateEmployees(IReadOnlyList<MessageEmployee> rows)
    {if(rows.Any(x=>x.Id<=0 || string.IsNullOrEmpty(x.Name)) || rows.Select(x=>x.Id).Distinct().Count()!=rows.Count)throw new InvalidDataException("Invalid mailing employees.");}
    private static void ValidatePage<T>(SelectionPage<T> page,PageRequest request,Func<T,int> id)
    {if(page.Items.Count>request.Size || page.Items.Any(x=>id(x)<=0) || page.Items.Select(id).Distinct().Count()!=page.Items.Count)throw new InvalidDataException("Invalid selection page.");}
    /// <summary>Управляет сроком и диагностикой каждого вызова. Ошибки остаются безопасными и наблюдаются ожидающим контроллером.</summary>
    private async Task<T> RunAsync<T>(string operation,Func<CancellationToken,Task<T>> action,CancellationToken token)
    {
        using var deadline=new DocView.Application.DatabaseAwareDeadline(timeout??TimeSpan.FromSeconds(30));
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,deadline.Token);
        using var scope=logger.BeginScope(new Dictionary<string,object>{{"OperationId",Guid.NewGuid()},{"Operation","MailingList."+operation},{"Provider",store.GetType().Name}});
        var watch=Stopwatch.StartNew();string outcome="Failed";logger.LogInformation("Mailing list operation started");
        try{linked.Token.ThrowIfCancellationRequested();var result=await action(linked.Token).ConfigureAwait(false);outcome="Completed";return result;}
        catch(OperationCanceledException) when(token.IsCancellationRequested){outcome="Cancelled";throw;}
        catch(OperationCanceledException) when(deadline.IsCancellationRequested){outcome="TimedOut";throw new TimeoutException("Mailing list operation deadline exceeded.");}
        catch(Exception error)
        {
            var types=new List<string>();for(Exception? current=error;current is not null;current=current.InnerException)types.Add(current.GetType().Name);
            logger.LogError(error,"Mailing list operation failed: {ExceptionTypes}",string.Join(" -> ",types));throw;
        }
        finally{logger.LogInformation("Mailing list operation ended: {Outcome}; elapsed {ElapsedMs} ms",outcome,watch.ElapsedMilliseconds);}
    }
}
