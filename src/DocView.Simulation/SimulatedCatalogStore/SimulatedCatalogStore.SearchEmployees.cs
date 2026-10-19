using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Явные сведения справочника сотрудников для исходных перестановок имени и допустимости исторического состояния.</summary>
/// <remarks>Russian name fields are supplied unnormalized; the simulator derives their RL copies with the
/// shared Fold rule. Caption is the simulated operator-language name. No SQL collation/authorization is emulated.</remarks>
public sealed record SimulatedSearchEmployee(int Id, string Caption, int State, string Last, string First, string Middle, string LastLatin, string FirstLatin);
/// <summary>Справочник исторических критериев сотрудников по скопированным явным сведениям, отдельный от активных получателей отправки.</summary>
public sealed partial class SimulatedCatalogStore : ISearchEmployeeReader
{
    private IReadOnlyList<SimulatedSearchEmployee> searchEmployeeDirectory = [];
    /// <summary>Только сведения сборки зависимостей; результат — неизменные записи, набор защищён копированием.</summary>
    public IReadOnlyList<SimulatedSearchEmployee> SearchEmployeeDirectory
    { get => searchEmployeeDirectory; init => searchEmployeeDirectory = Array.AsReadOnly(value.ToArray()); }
    /// <inheritdoc />
    public Task<LookupPage> ReadSearchEmployeesAsync(EmployeeSearch search, PageRequest page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var rows = searchEmployeeDirectory.Where(e => e.State < 5 && MatchesEmployee(e, search)).OrderBy(e => e.Caption, StringComparer.Ordinal).ThenBy(e => e.Id)
            .Skip(page.Offset).Take(page.Size + 1).Select(e => new LookupEntry(e.Id, e.Caption)).ToArray();
        return Task.FromResult(new LookupPage(rows.Take(page.Size).ToArray(), rows.Length > page.Size));
    }
    /// <inheritdoc />
    public Task<IReadOnlyList<LookupEntry>> ReadSearchEmployeeNamesAsync(IReadOnlyList<int> ids, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<LookupEntry>>(searchEmployeeDirectory.Where(e => ids.Contains(e.Id)).Select(e => new LookupEntry(e.Id, e.Caption)).ToArray());
    }
    private static bool MatchesEmployee(SimulatedSearchEmployee employee, EmployeeSearch search)
    {
        if (search.Browse) return true;
        string f = EmployeeSearch.Fold(employee.Last), i = EmployeeSearch.Fold(employee.First), o = EmployeeSearch.Fold(employee.Middle);
        bool Prefix(string text, int index) => text.StartsWith(search.Folded[index], StringComparison.OrdinalIgnoreCase);
        return search.Folded.Count switch
        {
            1 => Prefix(f, 0) || Prefix(i, 0) || Prefix(employee.LastLatin, 0) || Prefix(employee.FirstLatin, 0),
            2 => Prefix(f, 0) && Prefix(i, 1) || Prefix(i, 0) && Prefix(o, 1) || Prefix(i, 0) && Prefix(f, 1) ||
                Prefix(employee.LastLatin, 0) && Prefix(employee.FirstLatin, 1) || Prefix(employee.FirstLatin, 0) && Prefix(employee.LastLatin, 1),
            3 => Prefix(f, 0) && Prefix(i, 1) && Prefix(o, 2) || Prefix(i, 0) && Prefix(o, 1) && Prefix(f, 2),
            _ => false
        };
    }
}
