using DocView.Domain;

namespace DocView.Application;

/// <summary>Справочник DS_person только для чтения; разрешения и видимость SID проверяются при каждом чтении.</summary>
public interface IFaxRecipientReader
{
    /// <summary>Читает ограниченную страницу по началу строки через подтверждённое соединение текущего исполнителя.</summary>
    Task<FaxRecipientPage> SearchAsync(FaxRecipientQuery query, CancellationToken token);
    /// <summary>Читает ровно один текущий контакт; удаление, отзыв доступа и неоднозначный идентификатор возвращают отсутствие контакта.</summary>
    Task<FaxRecipient?> ReadAsync(int actorId, int contactId, CancellationToken token, int? personId = null);
}

/// <summary>Исходное преобразование офиса и страны; предоставляется отдельно от DS_person, без клиентских значений по умолчанию.</summary>
public interface IFaxDialNumberResolver
{
    /// <summary>Преобразует локальный номер для набора по зафиксированному рабочему месту; звонок не выполняет.</summary>
    Task<string?> ResolveAsync(int actorId, string number, CancellationToken token);
}

/// <summary>Полномочия выбора только для чтения и завершающая перепроверка; без изменения справочника и передачи.</summary>
public sealed class FaxRecipientService(IFaxRecipientReader reader, IFaxDialNumberResolver? numbers = null)
{
    /// <summary>Отклоняет неверные и чрезмерные запросы до обращения к поставщику.</summary>
    public async Task<FaxRecipientPage> SearchAsync(FaxRecipientQuery query, CancellationToken token)
    {
        if (!query.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var page = await reader.SearchAsync(query, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (page.Items.IsDefault || page.Items.Length > 50 || page.Items.Any(item => item is null || !item.IsValid() ||
            query.PersonId.HasValue && item.PersonId != query.PersonId) ||
            page.Items.Select(item => (item.ContactId, item.PersonId)).Distinct().Count() != page.Items.Length)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return page;
    }

    /// <summary>Явное подтверждение повторно читает точный идентификатор и определяет исходный номер.</summary>
    public async Task<FaxRecipientSelection> ConfirmAsync(int actorId, FaxRecipient contact, CancellationToken token)
    {
        if (actorId <= 0 || contact is null || !contact.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var current = await reader.ReadAsync(actorId, contact.ContactId, token, contact.PersonId).ConfigureAwait(false);
        if (current != contact) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        string? number = contact.Number.StartsWith('+') ? contact.Number : numbers is null ? null :
            await numbers.ResolveAsync(actorId, contact.Number, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var selection = new FaxRecipientSelection(actorId, contact, number ?? "");
        if (!selection.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return selection;
    }

    /// <summary>Свежая проверка сведений контакта и определённого назначения перед отправкой.</summary>
    public async Task<bool> AuthorizeAsync(FaxRecipientSelection selection, CancellationToken token)
    {
        if (!selection.IsValid()) return false;
        try { return await ConfirmAsync(selection.ActorId, selection.Contact, token).ConfigureAwait(false) == selection; }
        catch (DeliveryRefusalException) { return false; }
    }
}
