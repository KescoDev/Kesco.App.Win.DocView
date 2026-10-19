using DocView.Domain;

namespace DocView.Application;

/// <summary>Read-only DS_person directory; permission and SID visibility are rechecked on each read.</summary>
public interface IFaxRecipientReader
{
    /// <summary>Reads a bounded prefix page using the current actor's authenticated connection.</summary>
    Task<FaxRecipientPage> SearchAsync(FaxRecipientQuery query, CancellationToken token);
    /// <summary>Reads exactly one current contact; deletion, revocation or ambiguous identity returns no contact.</summary>
    Task<FaxRecipient?> ReadAsync(int actorId, int contactId, CancellationToken token, int? personId = null);
}

/// <summary>Original office/country conversion; supplied separately from DS_person, without client defaults.</summary>
public interface IFaxDialNumberResolver
{
    /// <summary>Converts a local dial string using captured workstation identity; never places a call.</summary>
    Task<string?> ResolveAsync(int actorId, string number, CancellationToken token);
}

/// <summary>Read-only chooser authority and final revalidation; no directory mutation or transmission.</summary>
public sealed class FaxRecipientService(IFaxRecipientReader reader, IFaxDialNumberResolver? numbers = null)
{
    /// <summary>Rejects invalid/unbounded queries before the provider is entered.</summary>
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

    /// <summary>Explicit confirmation rereads the exact identity and resolves its original number.</summary>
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

    /// <summary>Fresh pre-dispatch validation of both contact facts and resolved destination.</summary>
    public async Task<bool> AuthorizeAsync(FaxRecipientSelection selection, CancellationToken token)
    {
        if (!selection.IsValid()) return false;
        try { return await ConfirmAsync(selection.ActorId, selection.Contact, token).ConfigureAwait(false) == selection; }
        catch (DeliveryRefusalException) { return false; }
    }
}
