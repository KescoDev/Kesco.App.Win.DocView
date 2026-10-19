namespace DocView.Domain;

/// <summary>One message's participant identities and text, borrowed for a bounded sorting evaluation.</summary>
public sealed record FolderRuleMessage(int SenderId, IReadOnlyList<int> RecipientIds, string Text);

/// <summary>Nonvisual facts used by the isolated rule matcher; adapters resolve hierarchy/link expansions beforehand.</summary>
/// <remarks>Effective signer identities already account for substitute authors and exclude restriction type 101.</remarks>
public sealed record FolderRuleMatchFacts(int DocumentId, int TypeId, IReadOnlyList<FolderRuleMessage> Messages,
    IReadOnlySet<int> EffectiveSigners, IReadOnlySet<int> Persons);

/// <summary>Pure manual folder-rule conjunction used by simulation; SQL has an equivalent provider-specific predicate.</summary>
/// <remarks>Message conditions intentionally use independent messages, like sp_ПрименитьПравилоПапкиДокументов.
/// Caller borrows the facts only for this invocation. Type and directed relationship sets must be authorized;
/// a missing anchor must be reported by the adapter before matching. Case matching here is an approximation
/// of Cyrillic_General_CI_AS; SQL integration establishes actual collation behavior.</remarks>
public static class FolderRuleMatcher
{
    /// <summary>Evaluates every active persisted condition without side effects, UI or database dependencies.</summary>
    public static bool Matches(FolderRuleDefinition rule, int ownerId, FolderRuleMatchFacts facts,
        IReadOnlySet<int> types, IReadOnlySet<int> related, IReadOnlySet<int> unrelated)
    {
        bool direction = rule.Mode == FolderRuleMode.Sent
            ? facts.Messages.Any(m => m.SenderId == ownerId)
            : facts.Messages.Any(m => m.RecipientIds.Contains(ownerId));
        return direction &&
            (rule.SenderId is null || facts.Messages.Any(m => m.SenderId == rule.SenderId && m.RecipientIds.Contains(ownerId))) &&
            (rule.RecipientId is null || facts.Messages.Any(m => m.SenderId == ownerId && m.RecipientIds.Contains(rule.RecipientId.Value))) &&
            (rule.SignerId is null || facts.EffectiveSigners.Contains(rule.SignerId.Value)) &&
            (rule.NotSignerId is null || !facts.EffectiveSigners.Contains(rule.NotSignerId.Value)) &&
            (rule.TypeId is null || types.Contains(facts.TypeId)) &&
            (rule.PersonId is null || facts.Persons.Contains(rule.PersonId.Value)) &&
            (rule.NotPersonId is null || !facts.Persons.Contains(rule.NotPersonId.Value)) &&
            (rule.RelatedDocumentId is null || related.Contains(facts.DocumentId)) &&
            (rule.UnrelatedDocumentId is null || !unrelated.Contains(facts.DocumentId)) &&
            (rule.MessageText is null || facts.Messages.Any(m => m.Text.Contains(SearchCopy(rule.MessageText), StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Reproduces fn_ReplaceKeySymbols whitespace changes; SQL metacharacters are literal in Contains.</summary>
    public static string SearchCopy(string text) => text.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Replace('\u00a0', ' ');
}
