using DocView.Domain;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>One legacy work-history tuple: add or end-work against a single document and folder, not a whole batch snapshot.</summary>
public sealed record WorkHistoryEntry(int DocumentId, WorkFolderKey Folder, bool WasAddition)
{
    /// <summary>Non-sensitive description used by history menus; no message/document body is retained.</summary>
    public string Caption => $"{(WasAddition ? "Добавление в работу" : "Завершение работы")}: документ {DocumentId}, {(Folder.FolderId is int id ? $"папка {id}" : "корень")}";
}

/// <summary>Application-owned legacy history policy, explicitly selected by the user; used only through WorkHistoryController.</summary>
/// <remarks>50 LIFO entries in memory. New registrations clear redo. Mixed-group add records only the first document;
/// folder removal has no history; end-work restores only the captured source folder. Message reading is never reversed.
/// One provider transaction per replayed tuple; caller serializes calls and owns returned tasks. No retry or UI dependency.</remarks>
public sealed class WorkHistory(WorkBatchService service,ILogger<WorkHistory>? logger=null)
{
    private readonly List<WorkHistoryEntry> undo=[];
    private readonly List<WorkHistoryEntry> redo=[];
    /// <summary>Legacy history bound; older entries are discarded without database work.</summary>
    public const int Capacity=50;
    /// <summary>Newest-first immutable snapshot for the undo menu.</summary>
    public IReadOnlyList<WorkHistoryEntry> Undo=>undo.AsEnumerable().Reverse().ToArray();
    /// <summary>Newest-first immutable snapshot for the redo menu.</summary>
    public IReadOnlyList<WorkHistoryEntry> Redo=>redo.AsEnumerable().Reverse().ToArray();
    /// <summary>Registers a confirmed AddToWork command, including a duplicate as legacy FolderSelectDialog does on this schema.</summary>
    public void RecordAdded(WorkPlacementReceipt receipt)=>Record(new(receipt.DocumentId,receipt.Placement.Folder,true));
    /// <summary>Registers exact legacy entries after a successful batch, preserving original UI document/folder order.</summary>
    public void RecordBatch(WorkBatchRequest request,WorkFolderKey source)
    {
        if(source.EmployeeId!=request.EmployeeId)throw new ArgumentException("History source owner mismatch.");
        if(request.EndWork)
            foreach(int id in request.DocumentIds)Record(new(id,source,false));
        else
            foreach(var change in request.Changes.Where(x=>x.Present))Record(new(request.DocumentIds[0],change.Folder,true));
    }
    private void Record(WorkHistoryEntry entry)
    {if(undo.Count==Capacity)undo.RemoveAt(0);undo.Add(entry);redo.Clear();}
    /// <summary>Replays up to count entries sequentially; null/unavailable stops without popping that entry. Messages are untouched.</summary>
    /// <remarks>Earlier entries remain committed if a later entry fails, as in legacy multiple-undo.
    /// Confirmed results move stacks even when the desired membership already exists/does not exist.</remarks>
    public async Task<int> ReplayAsync(bool forward,int count,CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if(count>Capacity)throw new ArgumentOutOfRangeException(nameof(count));
        var from=forward ? redo : undo;var to=forward ? undo : redo;int completed=0;
        var watch=Stopwatch.StartNew();
        using var scope=logger?.BeginScope(new Dictionary<string,object>{["OperationId"]=Guid.NewGuid(),["Operation"]=forward ? "WorkHistory.Redo" : "WorkHistory.Undo",["RequestedCount"]=count});
        logger?.LogInformation("Work history started");
        try
        {
            while(completed<count && from.Count>0)
            {
                token.ThrowIfCancellationRequested();var entry=from[^1];
                bool present=forward ? entry.WasAddition : !entry.WasAddition;
                var receipt=await service.ApplyAsync(new(entry.Folder.EmployeeId,[entry.DocumentId],[new(entry.Folder,present)]),token);
                if(receipt is null)break;
                from.RemoveAt(from.Count-1);if(to.Count==Capacity)to.RemoveAt(0);to.Add(entry);completed++;
            }
            return completed;
        }
        catch(OperationCanceledException){logger?.LogInformation("Work history cancelled");throw;}
        catch(Exception error){logger?.LogError("Work history failed: {ExceptionType}",error.GetType().Name);throw;}
        finally{logger?.LogInformation("Work history ended: {CompletedCount}; elapsed {ElapsedMs} ms",completed,watch.ElapsedMilliseconds);}
    }
    /// <summary>Clears only in-memory history, including after an uncertain response; never changes documents or memberships.</summary>
    public void Clear(){undo.Clear();redo.Clear();}
}
