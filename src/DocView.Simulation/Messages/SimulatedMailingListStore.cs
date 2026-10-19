using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Явная подмена списков рассылки и сотрудников в памяти для тестов интерфейса и приложения; при ошибке SQL не выбирается.</summary>
/// <remarks>One short lock protects list contents/identity allocation. No external sends, persistence or production ACL simulation.
/// Caller-provided substitution state controls visibility of the synthetic employee-2 list; only employee 1 owns writable lists.</remarks>
public sealed class SimulatedMailingListStore(Func<bool>? hasSubstitution=null) : IMailingListStore
{
    private readonly object sync=new(); // Protects atomic snapshots and replacement of member/share sets.
    private readonly Dictionary<int,Entry> lists=new()
    {
        [1]=new(1,"Мой список",[2,3],[]),
        [2]=new(2,"Список замещаемого",[1,3],[]),
        [3]=new(3,"Общий список",[1,2],[1])
    };
    private int nextId=4;
    private static readonly MessageEmployee[] employees=[new(1,"Тестовый оператор"),new(2,"Тестовый проверяющий"),new(3,"Тестовый наблюдатель")];
    /// <inheritdoc />
    public Task<SelectionPage<MailingListSummary>> ListAsync(PageRequest page,bool sortByAuthor,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();lock(sync)
        {
            var rows=lists.Where(x=>Visible(x.Value)).Select(x=>Summary(x.Key,x.Value));
            var sorted=sortByAuthor?rows.OrderBy(x=>x.Author).ThenBy(x=>x.Name).ThenBy(x=>x.Id):rows.OrderBy(x=>x.Name).ThenBy(x=>x.Id);
            return Task.FromResult(Page(sorted,page));
        }
    }
    /// <inheritdoc />
    public Task<MailingListDetails?> GetAsync(int id,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();lock(sync)
        {
            if(!lists.TryGetValue(id,out var entry) || !Visible(entry))return Task.FromResult<MailingListDetails?>(null);
            return Task.FromResult<MailingListDetails?>(new(Summary(id,entry),Names(entry.Members),entry.Owner==1?Names(entry.Shared):[]));
        }
    }
    /// <inheritdoc />
    public Task<SelectionPage<MessageEmployee>> SearchEmployeesAsync(string query,PageRequest page,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();var parsed=new EmployeeSearch(query);
        var matches=employees.Where(e=>parsed.Browse || parsed.Words.Count is >0 and <4 && parsed.Folded.All(w=>EmployeeSearch.Fold(e.Name).Contains(w,StringComparison.OrdinalIgnoreCase))).OrderBy(e=>e.Name);
        return Task.FromResult(Page(matches,page));
    }
    /// <inheritdoc />
    public Task<int?> SaveAsync(int? id,string name,IReadOnlyList<int> members,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();lock(sync)
        {
            if(id.HasValue && (!lists.TryGetValue(id.Value,out var entry) || entry.Owner!=1))return Task.FromResult<int?>(null);
            MailingListRules.ValidateName(name);int[] captured=MailingListRules.CaptureEmployees(members,false);Names(captured);
            int result=id??nextId++;lists[result]=new(1,name,captured,id.HasValue?lists[result].Shared:[]);return Task.FromResult<int?>(result);
        }
    }
    /// <inheritdoc />
    public Task<bool> ShareAsync(int id,IReadOnlyList<int> recipients,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();lock(sync)
        {
            if(!lists.TryGetValue(id,out var entry) || entry.Owner!=1)return Task.FromResult(false);
            int[] captured=MailingListRules.CaptureEmployees(recipients,true);Names(captured);lists[id]=entry with{Shared=captured};return Task.FromResult(true);
        }
    }
    /// <inheritdoc />
    public Task<bool> DeleteAsync(int id,CancellationToken token)
    {token.ThrowIfCancellationRequested();lock(sync)return Task.FromResult(lists.TryGetValue(id,out var entry) && entry.Owner==1 && lists.Remove(id));}
    private bool Visible(Entry entry)=>entry.Owner==1 || hasSubstitution?.Invoke()==true && entry.Owner==2 || entry.Shared.Contains(1);
    private static MailingListSummary Summary(int id,Entry entry)=>new(id,entry.Name,entry.Owner==1?"":employees.Single(e=>e.Id==entry.Owner).Name,entry.Owner==1,entry.Owner==1 && entry.Shared.Length>0);
    private static MessageEmployee[] Names(IEnumerable<int> ids)=>ids.Select(id=>employees.Single(e=>e.Id==id)).OrderBy(e=>e.Name).ToArray();
    private static SelectionPage<T> Page<T>(IEnumerable<T> rows,PageRequest page)
    {var result=rows.Skip(page.Offset).Take(page.Size+1).ToArray();return new(result.Take(page.Size).ToArray(),result.Length>page.Size);}
    private sealed record Entry(int Owner,string Name,int[] Members,int[] Shared);
}
