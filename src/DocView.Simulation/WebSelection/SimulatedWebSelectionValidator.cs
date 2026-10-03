using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Explicit web-selection validator over a captured synthetic directory and independently checked draft/origin.</summary>
/// <remarks>Demo/contract fixtures supply selectable IDs and context validation; there is no production-directory fallback.</remarks>
public sealed class SimulatedWebSelectionValidator:IWebSelectionValidator
{
    private readonly IReadOnlySet<int> persons,employees;
    private readonly Func<WebSelectionContext,CancellationToken,Task<bool>> current;
    /// <summary>Copies fixture IDs and borrows an asynchronous current-context check owned by the scenario/composition.</summary>
    public SimulatedWebSelectionValidator(IEnumerable<int> persons,IEnumerable<int> employees,
        Func<WebSelectionContext,CancellationToken,Task<bool>> current)
    {this.persons=persons.ToHashSet();this.employees=employees.ToHashSet();this.current=current;}
    /// <inheritdoc />
    public async Task<bool> ValidateAsync(WebSelectionContext context,IReadOnlyList<int> ids,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();if(!await current(context,token).ConfigureAwait(false))return false;
        token.ThrowIfCancellationRequested();var available=context.Kind==LookupKind.Person?persons:employees;
        return context.Kind is LookupKind.Person or LookupKind.Employee&&ids.All(available.Contains);
    }
}
