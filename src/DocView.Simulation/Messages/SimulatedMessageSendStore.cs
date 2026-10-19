using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Явный демонстрационный отправитель без внешней доставки; подтверждает искусственные фиксации и добавляет отправленные сообщения в демонстрационное представление оператора.</summary>
/// <remarks>One lock protects queue identity/state. MissingEmployeeId simulates disappearance before prepare for DIV-003 tests.
/// SQL integration tests, not this adapter, establish trigger, rule, recipient-work and authorization behavior.</remarks>
public sealed class SimulatedMessageSendStore(IWorkBatchStore work,SimulatedArchiveReader owner) : IMessageSendStore,IMessageComposeReader
{
    private readonly object sync=new(); // Owns synthetic identity allocation and queued/dispatched state.
    private readonly Dictionary<int,MessageSubmission> queued=[];
    private readonly HashSet<int> dispatched=[];
    private int nextId=2000;
    /// <summary>Событие только теста удаляет сотрудника из последующих подготовок без периодического опроса.</summary>
    public int? MissingEmployeeId {get;set;}
    /// <inheritdoc />
    public async Task<MessageComposeContext?> LoadAsync(IReadOnlyList<int> documents,CancellationToken token)
    {
        var state=await work.ReadBatchAsync(1,documents,token).ConfigureAwait(false);if(state is null)return null;
        List<MessageEmployee> subscribers=[];
        if(state.Documents.Any(d=>d.Placements.Count>0))subscribers.Add(new(1,"Тестовый оператор"));
        var other=await work.ReadBatchAsync(2,documents,token).ConfigureAwait(false);
        if(other?.Documents.Any(d=>d.Placements.Count>0)==true)subscribers.Add(new(2,"Тестовый проверяющий"));
        return new(1,subscribers);
    }
    /// <inheritdoc />
    public async Task<MessageQueuedReceipt?> PrepareAsync(MessageSubmission message,CancellationToken token)
    {
        if(await work.ReadBatchAsync(1,[message.DocumentId],token).ConfigureAwait(false) is null)return null;
        lock(sync)
        {
            token.ThrowIfCancellationRequested();
            if(message.RecipientIds.Any(id=>id is <1 or >3 || id==MissingEmployeeId))return null;
            int id=nextId++;queued.Add(id,message with{RecipientIds=message.RecipientIds.ToArray()});return new(id,message.DocumentId);
        }
    }
    /// <inheritdoc />
    public Task<bool> DispatchAsync(MessageQueuedReceipt receipt,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();lock(sync)
        {
            if(!queued.TryGetValue(receipt.MessageId,out var message) || message.DocumentId!=receipt.DocumentId)return Task.FromResult(false);
            if(dispatched.Add(receipt.MessageId))owner.RecordSentMessage(receipt.MessageId,message);
            return Task.FromResult(true);
        }
    }
}
