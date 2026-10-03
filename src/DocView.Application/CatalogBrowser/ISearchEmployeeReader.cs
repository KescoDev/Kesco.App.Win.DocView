using DocView.Domain;

namespace DocView.Application;

/// <summary>Historical employee criteria directory, deliberately separate from eligible message recipients.</summary>
/// <remarks>EmployeeListSearchForm includes source states below 5. Its selected-code name reads do not impose
/// an active-only filter. All calls are read-only, bounded and cancellable; no external HTML service is assumed.</remarks>
public interface ISearchEmployeeReader
{
    /// <summary>Pages matches for one source-style name expression, with DIV-047 literal punctuation preserved.</summary>
    Task<LookupPage> ReadSearchEmployeesAsync(EmployeeSearch search, PageRequest page, CancellationToken token);
    /// <summary>Resolves at most 100 visible selected IDs; missing employees are omitted, not fabricated or replaced.</summary>
    Task<IReadOnlyList<LookupEntry>> ReadSearchEmployeeNamesAsync(IReadOnlyList<int> ids, CancellationToken token);
}
