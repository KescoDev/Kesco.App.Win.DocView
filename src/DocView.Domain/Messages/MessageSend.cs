namespace DocView.Domain;

/// <summary>Намерение составления для сотрудника: выбор общего сообщения и необязательный независимый личный текст.</summary>
public sealed record MessageRecipientDraft(int EmployeeId, bool Common, string PersonalText = "");

/// <summary>Одно нормализованное сообщение одного документа; получатели и тело фиксируются до асинхронной отправки.</summary>
/// <remarks>Body is sensitive and must never be logged. Personal messages have exactly one recipient.</remarks>
public sealed record MessageSubmission(int DocumentId, string Body, IReadOnlyList<int> RecipientIds, bool Personal)
{
    /// <summary>Необязательный зафиксированный реальный отправитель; ноль сохраняет существующие входы без такой фиксации.</summary>
    public int ActorId { get; init; }
    /// <inheritdoc />
    public override string ToString() => nameof(MessageSubmission);
}

/// <summary>Зафиксированное сообщение и идентификатор очереди, отдельные от подтверждения успешной доставки.</summary>
public sealed record MessageQueuedReceipt(int MessageId, int DocumentId);

/// <summary>Неизменный непустой план отправки, построенный до операций БД и удаления из рабочего списка.</summary>
/// <remarks>Preserves personal-before-common ordering and captured document order from SendMessageDialog.
/// DIV-001 deliberately rejects whitespace-only sends instead of allowing SendAndDel to delete work without a message.
/// Resources and database authorization belong to Application/provider, not this value.</remarks>
public sealed class MessageSendPlan
{
    private MessageSendPlan(int[] ids, MessageSubmission[] messages)
    { DocumentIds = Array.AsReadOnly(ids); Messages = Array.AsReadOnly(messages); }

    /// <summary>Зафиксированный набор различных документов для удаления только после доставки всех сообщений.</summary>
    public IReadOnlyList<int> DocumentIds { get; }
    /// <summary>Непустые упорядоченные сообщения; каждый набор получателей отдельно зафиксирован и доступен только для чтения.</summary>
    public IReadOnlyList<MessageSubmission> Messages { get; }

    /// <summary>Нормализует весь текст, фиксирует идентификаторы, ограничивает работу и отклоняет фактически пустую отправку до побочных эффектов.</summary>
    /// <exception cref="ArgumentException">Invalid/oversized selection or text, personal text for multiple documents, or no actual message.</exception>
    public static MessageSendPlan Create(IReadOnlyList<int> documentIds, string commonText, IReadOnlyList<MessageRecipientDraft> recipients)
    {
        var ids = documentIds.ToArray(); var targets = recipients.ToArray();
        if (ids.Length is 0 or > 100 || ids.Any(id=>id<=0) || ids.Distinct().Count()!=ids.Length ||
            targets.Length>10000 || targets.Any(x=>x.EmployeeId<=0) || targets.Select(x=>x.EmployeeId).Distinct().Count()!=targets.Length)
            throw new ArgumentException("Invalid message selection.");
        string common = Normalize(commonText);
        var personal = targets.Select(x=>(x.EmployeeId, Body:Normalize(x.PersonalText))).Where(x=>x.Body.Length>0).ToArray();
        if (ids.Length!=1 && personal.Length>0) throw new ArgumentException("Personal text requires one document.");
        var shared = Array.AsReadOnly(targets.Where(x=>x.Common).Select(x=>x.EmployeeId).ToArray());
        List<MessageSubmission> messages=[];
        foreach (var item in personal) messages.Add(new(ids[0],item.Body,Array.AsReadOnly(new[]{item.EmployeeId}),true));
        if (common.Length>0 && shared.Count>0)
            foreach (int id in ids) messages.Add(new(id,common,shared,false));
        if (messages.Count==0) throw new ArgumentException("Enter message text and select a recipient.");
        if (messages.Sum(x=>(long)x.RecipientIds.Count)>10000) throw new ArgumentException("Message recipient batch is too large.");
        return new(ids,messages.ToArray());
    }

    private static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if(text.Length>1000) throw new ArgumentException("Message text exceeds 1000 characters.");
        return text.Trim();
    }
}
