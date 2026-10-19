using System.Windows;
using DocView.Application;
using DocView.Browser.Contracts;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Связывает отделённые прежние поисковые редакторы с общим ограниченным контроллером веб-выбора и собственным представлением браузера.</summary>
/// <remarks>The parent editor disables draft changes while awaiting this adapter and supplies its close token.
/// Each invocation captures a new revision and returns only Application-validated IDs with authoritative directory
/// captions, in page-supplied order. Empty configuration fails explicitly without opening production pages.
/// Legacy host keeps session/bootstrap private and accepts only page-close cookies; server callback adoption is unnecessary.</remarks>
internal sealed class WebSelectionWorkflow(DesktopWebSelectionRuntime runtime, WebFormConfiguration configuration,
    CatalogBrowser catalog, ILogger logger, IWebFormAddressReader? databaseAddresses = null)
{
    private long revision;
    /// <summary>Сохраняет назначение выбора сотрудников и возвращает отделённый результат точно запрашивающему первому или второму списку.</summary>
    internal Task<IReadOnlyList<LookupEntry>?> ChooseEmployeesAsync(Window owner, SearchEmployeeChooserRequest request, CancellationToken token)
        => ChooseAsync(owner, LookupKind.Employee, configuration.EmployeeSelector,
            new("employee", true, request.Query, request.MessageParties, request.SecondList), token);
    /// <summary>Возвращает лиц отделённому списку PersonBlock; запись недавнего использования остаётся у существующей операции Application.</summary>
    internal Task<IReadOnlyList<LookupEntry>?> ChoosePersonsAsync(Window owner, string query, CancellationToken token)
        => ChooseAsync(owner, LookupKind.Person, configuration.PersonSelector, new("person", true, query), token);
    private async Task<IReadOnlyList<LookupEntry>?> ChooseAsync(Window owner, LookupKind kind, Uri? address, BrowserLookupIntent intent, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (databaseAddresses is not null)
            address = await databaseAddresses.ReadAsync(kind == LookupKind.Employee ? WebFormAddressKind.EmployeeSelector : WebFormAddressKind.PersonSelector, token);
        if (address is null || !await runtime.StartAsync(token)) throw new NotSupportedException("Web selector configuration is deferred or unavailable.");
        intent.Validate(); IReadOnlyList<int>? accepted = null;
        await using var controller = new WebSelectionViewModel(runtime.Broker);
        await controller.RunAsync(new(kind, true, Interlocked.Increment(ref revision)), async (session, ct) =>
        {
            var endpoint = runtime.Register(session, address);
            return await WebSelectionWindow.OpenAsync(owner, session, endpoint, address, configuration.AllowedOrigins, intent, logger, ct);
        }, ids => accepted = ids.ToArray(), token);
        token.ThrowIfCancellationRequested();
        if (controller.HasError || controller.Outcome == WebSelectionState.Expired) throw new InvalidOperationException(controller.Status);
        if (accepted is null) return null;
        var names = kind == LookupKind.Employee ? await catalog.SearchEmployeeNamesAsync(accepted, token) : await catalog.SearchPersonNamesAsync(accepted, token);
        var byId = names.ToDictionary(x => x.Id);
        if (accepted.Any(id => !byId.ContainsKey(id))) throw new InvalidOperationException("Selected directory entries are no longer available.");
        return accepted.Select(id => byId[id]).ToArray();
    }
}
