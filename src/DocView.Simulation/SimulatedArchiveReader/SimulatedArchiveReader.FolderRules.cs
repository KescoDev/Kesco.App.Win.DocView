using System.Text;
using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

public sealed partial class SimulatedArchiveReader : IFolderRuleReader, IFolderRuleWriter, IFolderRuleApplication
{
    // folderLock protects synthetic revisions/memberships; individual delete hooks can expose a verified prefix.
    private readonly Dictionary<int, FolderRuleSnapshot> folderRules = [];
    private int nextRuleId = 1;
    private long ruleRevision;
    private readonly Dictionary<int, FolderRuleMatchFacts> ruleFacts = [];
    private readonly List<(int Basis, int Result)> ruleLinks = [(1001, 1002), (1002, 1003), (1001, 1006)];
    private readonly Dictionary<int, (int? Parent, bool SynonymGroup)> ruleTypes = new()
    { [1] = (null, false), [2] = (1, false), [3] = (null, true), [4] = (3, false), [5] = (3, false) };
    private bool ruleAccess = true;

    /// <summary>Явное событие имитатора отзывает и восстанавливает доступ к правилам; рабочие разрешения не предполагаются.</summary>
    public void SetFolderRuleAccess(bool granted) { lock (folderLock) ruleAccess = granted; }
    /// <summary>Необязательная однозначная ошибка до фиксации для сценариев отката и отмены; до обработчика изменения не выполняются.</summary>
    public Action? BeforeFolderRuleCommit { get; set; }
    /// <summary>Вызывается перед каждым имитируемым удалением в исходном порядке; может внести одновременное изменение состояния, прав и отмену.</summary>
    public Action<int>? BeforeFolderRuleDelete { get; set; }
    /// <summary>Вызывается после удаления строки до нормального подтверждения; исключение моделирует потерю ответа, а не откат.</summary>
    public Action<int>? AfterFolderRuleDelete { get; set; }
    /// <summary>Заменяет искусственную запись сведений для правил без интеграции; владение фиксируется копированием списков и множеств.</summary>
    public void SetFolderRuleFacts(FolderRuleMatchFacts facts)
    {
        lock (folderLock) ruleFacts[facts.DocumentId] = facts with
        {
            Messages = facts.Messages.Select(m => m with { RecipientIds = m.RecipientIds.ToArray() }).ToArray(),
            EffectiveSigners = facts.EffectiveSigners.ToHashSet(),
            Persons = facts.Persons.ToHashSet()
        };
    }
    /// <summary>Добавляет искусственную направленную связь, включая циклы, без изменения архивных данных и разрешений.</summary>
    public void AddFolderRuleLink(int basis, int result) { lock (folderLock) ruleLinks.Add((basis, result)); }

    /// <summary>Вставляет полученное сообщение и имитирует существующую серверную маршрутизацию получателя в собственной области имитатора.</summary>
    /// <remarks>Single-message conditions differ from manual matching. Matching rules add all their destinations;
    /// an otherwise unplaced document falls back to root, like sp_ДоставкаСообщений. Publishes only after the
    /// explicit cancellation/fault point. No network delivery, production recipients or SQL audit is claimed.</remarks>
    public void ReceiveFolderRuleMessage(int documentId, int senderId, string text, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested(); lock (folderLock)
        {
            if (Lookup(documentId) is null || senderId is < 1 or > 3) throw new ArgumentException("Unknown simulated message identity.");
            var message = new FolderRuleMessage(senderId, [1], text);
            var facts = Facts(documentId) with { Messages = [message] };
            var destinations = folderRules.Values.Where(r => r.Definition.Mode == FolderRuleMode.Received && CanUseRules(r.Destination))
                .Where(r => AutomaticMatches(r.Definition with { RecipientId = null }, facts)).Select(r => r.Destination).Distinct().ToArray();
            bool inWork = new[] { Root }.Concat(folders.Values.Select(x => x.Key)).Any(key => VisibleDocuments(key).Any(x => x.DocumentId == documentId));
            BeforeFolderRuleCommit?.Invoke(); token.ThrowIfCancellationRequested();
            if (!sentMessages.TryGetValue(documentId, out var display)) sentMessages.Add(documentId, display = []);
            display.Insert(0, new(++nextReceivedRuleMessageId, text, Epoch.AddMinutes(ruleRevision + 1), senderId, $"Сотрудник {senderId}", "Тестовый оператор", false));
            if (!ruleReceivedMessages.TryGetValue(documentId, out var messages)) ruleReceivedMessages.Add(documentId, messages = []);
            messages.Add(message);
            foreach (var destination in destinations) if (!VisibleDocuments(destination).Any(x => x.DocumentId == documentId)) PublishMembership(new(documentId, destination, true));
            if (!inWork && destinations.Length == 0) PublishMembership(new(documentId, Root, true));
        }
    }
    private int nextReceivedRuleMessageId = 3000;
    private readonly Dictionary<int, List<FolderRuleMessage>> ruleReceivedMessages = [];

    /// <inheritdoc />
    public Task<FolderRulePage?> ReadAsync(WorkFolderKey destination, PageRequest page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (folderLock)
        {
            if (!CanUseRules(destination)) return Task.FromResult<FolderRulePage?>(null);
            var rows = folderRules.Values.Where(r => r.Destination == destination)
                .OrderBy(r => r.Definition.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id).Skip(page.Offset).Take(page.Size + 1).ToArray();
            return Task.FromResult<FolderRulePage?>(new(Array.AsReadOnly(rows.Take(page.Size).ToArray()), rows.Length > page.Size));
        }
    }

    /// <inheritdoc />
    public Task<FolderRuleWriteResult> SaveAsync(WorkFolderKey destination, FolderRuleDefinition definition,
        FolderRuleSnapshot? original, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (folderLock)
        {
            if (!CanUseRules(destination)) return Result(FolderRuleOutcome.Unavailable);
            var state = Revision(original); if (state != FolderRuleOutcome.Completed) return Result(state);
            if (!CanEncode(definition.Name) || definition.MessageText is { } text && !CanEncode(text)) return Result(FolderRuleOutcome.InvalidEncoding);
            if (!ReferencesExist(definition)) return Result(FolderRuleOutcome.InvalidReference);
            var other = folderRules.Values.Where(x => x.Destination == destination && x.Id != original?.Id).ToArray();
            if (other.Any(x => string.Equals(x.Definition.Name, definition.Name, StringComparison.OrdinalIgnoreCase))) return Result(FolderRuleOutcome.DuplicateName);
            if (other.Any(x => x.Definition with { Name = "", MessageText = null } == definition with { Name = "", MessageText = null } &&
                string.Equals(x.Definition.MessageText?.TrimEnd(' '), definition.MessageText?.TrimEnd(' '), StringComparison.OrdinalIgnoreCase)))
                return Result(FolderRuleOutcome.DuplicateConditions);
            if (original?.Definition == definition) return Task.FromResult(new FolderRuleWriteResult(FolderRuleOutcome.Unchanged, original));
            BeforeFolderRuleCommit?.Invoke(); token.ThrowIfCancellationRequested();
            var saved = new FolderRuleSnapshot(original?.Id ?? nextRuleId++, destination, definition, 1, Epoch.AddMilliseconds(++ruleRevision * 10));
            folderRules[saved.Id] = saved; return Task.FromResult(new FolderRuleWriteResult(FolderRuleOutcome.Completed, saved));
        }
    }

    /// <inheritdoc />
    public Task<FolderRuleDeleteResult> DeleteRulesAsync(IReadOnlyList<FolderRuleSnapshot> originals, CancellationToken token)
    {
        if (originals.Count is < 1 or > 200 || originals.Select(x => x.Id).Distinct().Count() != originals.Count ||
            originals.Any(x => x.Id <= 0 || x.Destination != originals[0].Destination)) throw new ArgumentException("Invalid captured rule selection.");
        token.ThrowIfCancellationRequested(); lock (folderLock)
        {
            foreach (var original in originals)
            {
                if (!CanUseRules(original.Destination)) return Task.FromResult(new FolderRuleDeleteResult(FolderRuleOutcome.Unavailable));
                var state = Revision(original); if (state != FolderRuleOutcome.Completed) return Task.FromResult(new FolderRuleDeleteResult(state));
            }
            BeforeFolderRuleCommit?.Invoke(); token.ThrowIfCancellationRequested();
            int confirmed = 0; bool dispatched = false;
            try
            {
                foreach (var original in originals)
                {
                    token.ThrowIfCancellationRequested(); BeforeFolderRuleDelete?.Invoke(original.Id); token.ThrowIfCancellationRequested();
                    var state = CanUseRules(original.Destination) ? Revision(original) : FolderRuleOutcome.Unavailable;
                    if (state != FolderRuleOutcome.Completed)
                    {
                        if (!dispatched) return Task.FromResult(new FolderRuleDeleteResult(state));
                        throw new FolderRuleException(Guid.NewGuid().ToString("N"), true, confirmed);
                    }
                    dispatched = true; folderRules.Remove(original.Id); AfterFolderRuleDelete?.Invoke(original.Id);
                    if (folderRules.ContainsKey(original.Id)) throw new InvalidDataException("Simulated deletion receipt unavailable.");
                    confirmed++;
                }
                if (originals.Any(x => folderRules.ContainsKey(x.Id))) throw new InvalidDataException("Simulated deletion series unavailable.");
                return Task.FromResult(new FolderRuleDeleteResult(FolderRuleOutcome.Completed, confirmed));
            }
            catch (Exception) when (dispatched) { throw new FolderRuleException(Guid.NewGuid().ToString("N"), true, confirmed); }
        }
    }

    /// <inheritdoc />
    public Task<FolderRulePreview> PreviewAsync(FolderRuleApplyRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (folderLock)
        {
            var (state, matches) = Matches(request);
            if (state != FolderRuleOutcome.Completed) return Task.FromResult(new FolderRulePreview(state));
            var delta = Changes(request, matches);
            return Task.FromResult(new FolderRulePreview(state, matches.Length, delta.Count(x => x.Present), delta.Count(x => !x.Present),
                Array.AsReadOnly(matches.Take(100).ToArray())));
        }
    }

    /// <inheritdoc />
    public Task<FolderRuleApplyResult> ApplyAsync(FolderRuleApplyRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (folderLock)
        {
            var (state, matches) = Matches(request);
            if (state != FolderRuleOutcome.Completed) return Task.FromResult(new FolderRuleApplyResult(state));
            var delta = Changes(request, matches);
            BeforeFolderRuleCommit?.Invoke(); token.ThrowIfCancellationRequested();
            foreach (var change in delta) PublishMembership(change);
            return Task.FromResult(new FolderRuleApplyResult(state, matches.Length,
                new(delta.Count(x => x.Present), delta.Count(x => !x.Present), 0) { Changes = Array.AsReadOnly(delta) }));
        }
    }

    private bool CanUseRules(WorkFolderKey key) => ruleAccess && key.EmployeeId == 1 && key.FolderId is int id && folders.ContainsKey(id);
    private FolderRuleOutcome Revision(FolderRuleSnapshot? original) => original is null ? FolderRuleOutcome.Completed :
        !folderRules.TryGetValue(original.Id, out var current) ? FolderRuleOutcome.Unavailable : current != original ? FolderRuleOutcome.Stale : FolderRuleOutcome.Completed;
    private static Task<FolderRuleWriteResult> Result(FolderRuleOutcome state) => Task.FromResult(new FolderRuleWriteResult(state));
    private static bool CanEncode(string text)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { return Encoding.GetEncoding(1251, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetByteCount(text) <= 300; }
        catch (EncoderFallbackException) { return false; }
    }
    private bool ReferencesExist(FolderRuleDefinition rule) =>
        new[] { rule.SenderId, rule.RecipientId, rule.SignerId, rule.NotSignerId }.All(x => x is null or >= 1 and <= 3) &&
        new[] { rule.PersonId, rule.NotPersonId }.All(x => x is null or >= 1 and <= 4) &&
        (rule.TypeId is null || ruleTypes.ContainsKey(rule.TypeId.Value)) &&
        new[] { rule.RelatedDocumentId, rule.UnrelatedDocumentId }.All(x => x is null || Lookup(x.Value) is not null);

    /// <summary>Раскрывает только исходную иерархию выбранного владельца, исключая назначение, но сохраняя корневую область.</summary>
    private (FolderRuleOutcome State, int[] Matches) Matches(FolderRuleApplyRequest request)
    {
        if (!CanUseRules(request.Rule.Destination) || request.Source.EmployeeId != 1 || request.Source.FolderId is int source && !folders.ContainsKey(source))
            return (FolderRuleOutcome.Unavailable, []);
        var state = Revision(request.Rule); if (state != FolderRuleOutcome.Completed) return (state, []);
        var rule = request.Rule.Definition; if (!ReferencesExist(rule)) return (FolderRuleOutcome.InvalidReference, []);
        var scopes = new HashSet<WorkFolderKey>();
        if (request.Source.FolderId is null) scopes.Add(request.Source);
        else if (request.Source != request.Rule.Destination) scopes.Add(request.Source);
        if (request.IncludeSubfolders)
        {
            var children = folders.Values.ToLookup(x => x.ParentId); var pending = new Stack<int?>(); pending.Push(request.Source.FolderId);
            while (pending.TryPop(out var parent)) foreach (var child in children[parent])
            { pending.Push(child.Key.FolderId); if (child.Key != request.Rule.Destination) scopes.Add(child.Key); }
        }
        var types = ExpandedTypes(rule); var related = Related(rule.RelatedDocumentId); var unrelated = Related(rule.UnrelatedDocumentId);
        var candidates = scopes.SelectMany(VisibleDocuments).Select(x => x.DocumentId).Distinct().Order();
        var matches = candidates.Where(id => FolderRuleMatcher.Matches(rule, 1, Facts(id), types, related, unrelated)).Take(1001).ToArray();
        return matches.Length > FolderRuleService.MaximumMatches ? (FolderRuleOutcome.CapacityExceeded, []) : (FolderRuleOutcome.Completed, matches);
    }

    private FolderRuleMatchFacts Facts(int id)
    {
        var facts = ruleFacts.GetValueOrDefault(id) ?? new(id, 1,
            MessageRows(id).Where(x => x.SenderId == 2).Select(x => new FolderRuleMessage(2, [1], x.Body)).ToArray(),
            id % 3 == 0 ? new HashSet<int> { 1 } : new HashSet<int>(), new HashSet<int> { id % 4 + 1 });
        if (!ruleSentMessages.ContainsKey(id) && !ruleReceivedMessages.ContainsKey(id)) return facts;
        // Данные маршрутизации отдельно сохраняют типизированных получателей; отображаемые названия не разбираются как идентификаторы.
        return facts with { Messages = facts.Messages.Concat(ruleSentMessages.GetValueOrDefault(id) ?? []).Concat(ruleReceivedMessages.GetValueOrDefault(id) ?? []).ToArray() };
    }
    private readonly Dictionary<int, List<FolderRuleMessage>> ruleSentMessages = [];
    private HashSet<int> ExpandedTypes(FolderRuleDefinition rule)
    {
        var set = new HashSet<int>(); if (rule.TypeId is not int anchor) return set;
        set.Add(anchor);
        if (rule.TypeExpansion.HasFlag(FolderRuleTypeExpansion.Descendants))
        {
            var pending = new Stack<int>(); pending.Push(anchor);
            while (pending.TryPop(out var parent)) foreach (var pair in ruleTypes.Where(x => x.Value.Parent == parent))
                if (set.Add(pair.Key)) pending.Push(pair.Key);
        }
        var parentId = ruleTypes[anchor].Parent;
        if (rule.TypeExpansion.HasFlag(FolderRuleTypeExpansion.Synonyms) && parentId is int parentKey && ruleTypes[parentKey].SynonymGroup)
            foreach (var pair in ruleTypes.Where(x => x.Value.Parent == parentId)) set.Add(pair.Key);
        return set;
    }
    /// <summary>Независимые направленные обходы, а не ненаправленная компонента связности; посещённые множества завершают циклы.</summary>
    private HashSet<int> Related(int? anchor)
    {
        var result = new HashSet<int>(); if (anchor is not int start) return result;
        result.Add(start);
        foreach (bool bases in new[] { true, false })
        {
            var visited = new HashSet<int> { start }; var pending = new Stack<int>(); pending.Push(start);
            while (pending.TryPop(out int current)) foreach (var edge in ruleLinks)
            {
                int next = bases ? edge.Basis : edge.Result;
                if ((bases ? edge.Result : edge.Basis) == current && Lookup(next) is not null && visited.Add(next))
                { result.Add(next); pending.Push(next); }
            }
        }
        return result;
    }
    private WorkMembershipChange[] Changes(FolderRuleApplyRequest request, int[] matches)
    {
        var destinationIds = VisibleDocuments(request.Rule.Destination).Select(x => x.DocumentId).ToHashSet();
        var rootIds = request.Source.FolderId is null ? VisibleDocuments(request.Source).Select(x => x.DocumentId).ToHashSet() : [];
        return matches.SelectMany(id =>
        {
            List<WorkMembershipChange> delta = [];
            if (!destinationIds.Contains(id)) delta.Add(new(id, request.Rule.Destination, true));
            if (rootIds.Contains(id)) delta.Add(new(id, request.Source, false));
            return delta;
        }).ToArray();
    }
    private void PublishMembership(WorkMembershipChange change)
    {
        var key = (change.DocumentId, change.Folder.FolderId);
        if (change.Present)
        {
            removedWork.Remove(key);
            if (!VisibleDocuments(change.Folder).Any(x => x.DocumentId == change.DocumentId)) addedWork[key] = Lookup(change.DocumentId)! with { WorkItemId = nextWorkItemId++ };
        }
        else { addedWork.Remove(key); removedWork.Add(key); }
    }

    /// <summary>Имитирует существующую автоматическую маршрутизацию отправителя, чья SQL-процедура намеренно не проверяет текст сообщения.</summary>
    /// <remarks>Called while folderLock is held when synthetic dispatch is recorded. Only the simulator's own
    /// operator workspace is modeled; real recipient delivery remains the SQL/server contract, not a claimed simulation.</remarks>
    private void RouteSentFolderRules(MessageSubmission submission)
    {
        if (!ruleSentMessages.TryGetValue(submission.DocumentId, out var messages)) ruleSentMessages.Add(submission.DocumentId, messages = []);
        messages.Add(new(1, submission.RecipientIds.ToArray(), submission.Body));
        var facts = Facts(submission.DocumentId) with { Messages = [messages[^1]] };
        foreach (var rule in folderRules.Values.Where(x => x.Definition.Mode == FolderRuleMode.Sent && CanUseRules(x.Destination)))
        {
            var definition = rule.Definition with { MessageText = null, SenderId = null };
            if (AutomaticMatches(definition, facts))
                PublishMembership(new(submission.DocumentId, rule.Destination, true));
        }
    }
    private bool AutomaticMatches(FolderRuleDefinition definition, FolderRuleMatchFacts facts)
    {
        if (!ReferencesExist(definition)) return false;
        var negative = Related(definition.UnrelatedDocumentId);
        if (definition.UnrelatedDocumentId is int ownAnchor && !HasRelationCycle(ownAnchor)) negative.Remove(ownAnchor);
        return FolderRuleMatcher.Matches(definition, 1, facts, ExpandedTypes(definition), Related(definition.RelatedDocumentId), negative);
    }
    private bool HasRelationCycle(int anchor)
    {
        var seen = new HashSet<int> { anchor }; var pending = new Stack<int>(); pending.Push(anchor);
        while (pending.TryPop(out int current)) foreach (var edge in ruleLinks.Where(x => x.Basis == current))
        { if (edge.Result == anchor) return true; if (seen.Add(edge.Result)) pending.Push(edge.Result); }
        return false;
    }
}
