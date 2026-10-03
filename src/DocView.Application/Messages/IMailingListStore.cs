using DocView.Domain;

namespace DocView.Application;

/// <summary>DB-neutral list manager and employee picker port. SQL and explicit simulation adapters implement it.</summary>
/// <remarks>Providers recheck current identity/access on every call. Each write owns one transaction;
/// positive IDs/true are committed confirmations, null/false means unavailable. No automatic retries.
/// Returned data is materialized and resource-free; adapters own connections and propagate cancellation.</remarks>
public interface IMailingListStore
{
    /// <summary>Lists visible own/substituted/shared lists with stable name/author ordering and one look-ahead row.</summary>
    Task<SelectionPage<MailingListSummary>> ListAsync(PageRequest page, bool sortByAuthor, CancellationToken token);
    /// <summary>Reads one still-visible list and its members; at most 10000 members/shares, otherwise an explicit error.</summary>
    Task<MailingListDetails?> GetAsync(int id, CancellationToken token);
    /// <summary>Searches eligible employees using legacy name/login matching. Empty input explicitly browses a bounded page.</summary>
    Task<SelectionPage<MessageEmployee>> SearchEmployeesAsync(string query, PageRequest page, CancellationToken token);
    /// <summary>Creates an own list or atomically replaces an existing own list's name/members, preserving sharing.</summary>
    Task<int?> SaveAsync(int? id, string name, IReadOnlyList<int> members, CancellationToken token);
    /// <summary>Atomically replaces an own list's sharing grants, preserving its name and members.</summary>
    Task<bool> ShareAsync(int id, IReadOnlyList<int> employees, CancellationToken token);
    /// <summary>Deletes an own list and its member/sharing rows; callers obtain explicit user confirmation first.</summary>
    Task<bool> DeleteAsync(int id, CancellationToken token);
}
