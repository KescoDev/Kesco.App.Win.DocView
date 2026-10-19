namespace DocView.Application;

/// <summary>Граница приложения только для чтения, используемая контроллером составления для фиксации реального отправителя и подписчиков документа.</summary>
/// <remarks>Caller owns the task; no UI context, writes or retries. A 30-second linked deadline bounds provider I/O.</remarks>
public sealed class MessageComposeService(IMessageComposeReader reader)
{
    /// <summary>Проверяет зафиксированные идентификаторы документов и полный ограниченный контекст до заполнения черновика отправки.</summary>
    public async Task<MessageComposeContext?> LoadAsync(IReadOnlyList<int> documents,CancellationToken token)
    {
        var ids=documents.ToArray();
        if(ids.Length is 0 or >100 || ids.Any(id=>id<=0) || ids.Distinct().Count()!=ids.Length)throw new ArgumentException("Invalid compose selection.");
        using var deadline=new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,deadline.Token);
        try
        {
            var result=await reader.LoadAsync(ids,linked.Token).ConfigureAwait(false);linked.Token.ThrowIfCancellationRequested();
            if(result is not null && (result.CurrentEmployeeId<=0 || result.Subscribers.Count>10000 || result.Subscribers.Any(x=>x.Id<=0) ||
                result.Subscribers.Select(x=>x.Id).Distinct().Count()!=result.Subscribers.Count))throw new InvalidDataException("Invalid compose context.");
            return result;
        }
        catch(OperationCanceledException) when(!token.IsCancellationRequested && deadline.IsCancellationRequested){throw new TimeoutException("Compose deadline exceeded.");}
    }
}
