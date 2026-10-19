using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>One SID-visible person contact, independent of a fax row and its Send permission.</summary>
public sealed record FaxRecipient(int ContactId, int PersonId, int? PersonLinkId, string Name,
    string Number, string Description, int ContactTypeId, int Category)
{
    /// <summary>Bounds directory values; only legacy fax category 3 is admitted.</summary>
    public bool IsValid() => ContactId > 0 && PersonId > 0 && (PersonLinkId is null or > 0) &&
        Category == 3 && ContactTypeId > 0 && Name is { Length: > 0 and <= 512 } &&
        Number is { Length: > 0 and <= 64 } && !Number.Any(char.IsControl) &&
        Description is { Length: <= 2048 };
    /// <summary>Does not include a dial destination in incidental formatting.</summary>
    public override string ToString() => nameof(FaxRecipient);
}

/// <summary>Bounded prefix lookup; a person scope or a real prefix is required.</summary>
public sealed record FaxRecipientQuery(int ActorId, int? PersonId, string Prefix, int Offset = 0)
{
    /// <summary>No unrestricted contact directory download and no unbounded offset.</summary>
    public bool IsValid() => ActorId > 0 && (PersonId is null or > 0) && Prefix is { Length: <= 128 } &&
        !Prefix.Any(char.IsControl) && (PersonId.HasValue || Prefix.Trim().Length >= 2) && Offset is >= 0 and <= 1000000;
}

/// <summary>At most fifty contacts; duplicate phone numbers retain separate contact identities.</summary>
public sealed record FaxRecipientPage(ImmutableArray<FaxRecipient> Items, bool HasMore);

/// <summary>Explicitly confirmed contact and exact resolved destination for one captured operator.</summary>
public sealed record FaxRecipientSelection(int ActorId, FaxRecipient Contact, string DialNumber)
{
    /// <summary>Only international numeric destinations; country/office prefixes are never guessed.</summary>
    public bool IsValid() => ActorId > 0 && Contact is not null && Contact.IsValid() &&
        DialNumber is { Length: >= 4 and <= 64 } && DialNumber[0] == '+' && DialNumber.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;
    /// <summary>Does not expose the destination through default formatting.</summary>
    public override string ToString() => nameof(FaxRecipientSelection);
}
