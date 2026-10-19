using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

public sealed partial class SimulatedSubstitutionArchive : IFolderRuleReader, IFolderRuleWriter, IFolderRuleApplication
{
    /// <summary>Направляет чтение правил через явное разрешение; независимо сопоставленные папки и правила не разделяют версии.</summary>
    public async Task<FolderRulePage?> ReadAsync(WorkFolderKey destination, PageRequest page, CancellationToken token)
    {
        if (Store(destination.EmployeeId) is not { } store) return null;
        var result = await store.ReadAsync(Local(destination), page, token).ConfigureAwait(false);
        return result is null || destination.EmployeeId == 1 ? result : result with
        { Items = result.Items.Select(x => ExternalRule(x)).ToArray() };
    }
    /// <inheritdoc />
    public async Task<FolderRuleWriteResult> SaveAsync(WorkFolderKey destination, FolderRuleDefinition definition,
        FolderRuleSnapshot? original, CancellationToken token)
    {
        if (Store(destination.EmployeeId) is not { } store) return new(FolderRuleOutcome.Unavailable);
        var result = await store.SaveAsync(Local(destination), destination.EmployeeId == 2 ? SwapEmployees(definition) : definition,
            original is null ? null : LocalRule(original), token).ConfigureAwait(false);
        return destination.EmployeeId == 1 || result.Rule is null ? result : result with { Rule = ExternalRule(result.Rule) };
    }
    /// <inheritdoc />
    public Task<FolderRuleDeleteResult> DeleteRulesAsync(IReadOnlyList<FolderRuleSnapshot> originals, CancellationToken token) =>
        Store(originals[0].Destination.EmployeeId) is { } store ? store.DeleteRulesAsync(originals.Select(LocalRule).ToArray(), token)
            : Task.FromResult(new FolderRuleDeleteResult(FolderRuleOutcome.Unavailable));
    /// <inheritdoc />
    public Task<FolderRulePreview> PreviewAsync(FolderRuleApplyRequest request, CancellationToken token) =>
        Store(request.Source.EmployeeId) is { } store ? store.PreviewAsync(LocalRequest(request), token)
            : Task.FromResult(new FolderRulePreview(FolderRuleOutcome.Unavailable));
    /// <inheritdoc />
    public async Task<FolderRuleApplyResult> ApplyAsync(FolderRuleApplyRequest request, CancellationToken token)
    {
        if (Store(request.Source.EmployeeId) is not { } store) return new(FolderRuleOutcome.Unavailable);
        var result = await store.ApplyAsync(LocalRequest(request), token).ConfigureAwait(false);
        return result with { Receipt = ExternalReceipt(result.Receipt, request.Source.EmployeeId) };
    }
    private static FolderRuleSnapshot LocalRule(FolderRuleSnapshot rule) => rule.Destination.EmployeeId == 1 ? rule :
        rule with { Id = rule.Id > 100000 ? rule.Id - 100000 : int.MaxValue, Destination = Local(rule.Destination), Definition = SwapEmployees(rule.Definition) };
    private static FolderRuleSnapshot ExternalRule(FolderRuleSnapshot rule) => rule with
    { Id = rule.Id + 100000, Destination = External(rule.Destination), Definition = SwapEmployees(rule.Definition) };
    private static FolderRuleApplyRequest LocalRequest(FolderRuleApplyRequest request) =>
        request with { Rule = LocalRule(request.Rule), Source = Local(request.Source) };
    private static FolderRuleDefinition SwapEmployees(FolderRuleDefinition d)
    {
        static int? Swap(int? id) => id switch { 1 => 2, 2 => 1, _ => id };
        return d with { SenderId = Swap(d.SenderId), RecipientId = Swap(d.RecipientId),
            SignerId = Swap(d.SignerId), NotSignerId = Swap(d.NotSignerId) };
    }
}
