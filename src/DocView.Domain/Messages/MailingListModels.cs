namespace DocView.Domain;

/// <summary>An employee identity and localized display name used in message recipients and mailing-list editors.</summary>
public sealed record MessageEmployee(int Id, string Name);

/// <summary>A visible recipient list; CanEdit represents the legacy owner's UI capability, rechecked by the write provider.</summary>
public sealed record MailingListSummary(int Id, string Name, string Author, bool CanEdit, bool HasShares);

/// <summary>Captured contents of a visible mailing list. Sharing details are exposed only to its owner.</summary>
public sealed record MailingListDetails(MailingListSummary List, IReadOnlyList<MessageEmployee> Members, IReadOnlyList<MessageEmployee> SharedWith);

/// <summary>A bounded page with a provider look-ahead flag, used by the list manager and employee picker.</summary>
public sealed record SelectionPage<T>(IReadOnlyList<T> Items, bool HasMore);

/// <summary>Legacy name/member invariants shared by mailing-list use cases and editors.</summary>
public static class MailingListRules
{
    /// <summary>Preserves whitespace and duplicate names; the old editor limits length but does not normalize names.</summary>
    public static void ValidateName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 100)
            throw new ArgumentException("Название должно содержать от 1 до 100 символов.", nameof(name));
    }

    /// <summary>Copies and deduplicates employee identities; empty sharing revokes access, but an empty member list is invalid.</summary>
    public static int[] CaptureEmployees(IEnumerable<int> ids, bool allowEmpty)
    {
        int[] result = ids.Distinct().ToArray();
        if ((!allowEmpty && result.Length == 0) || result.Length > 10000 || result.Any(id => id <= 0))
            throw new ArgumentException("Некорректный список сотрудников.", nameof(ids));
        return result;
    }
}
