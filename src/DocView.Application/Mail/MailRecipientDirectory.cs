using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Original external-email contacts of one explicitly selected visible person, including subordinate associations.</summary>
public interface IMailRecipientDirectory
{
    /// <summary>Returns a bounded read-only person contact set; construction and manual address input make no directory request.</summary>
    Task<ImmutableArray<MailRecipient>> ReadAsync(int actorId, int personId, CancellationToken token);
}
