namespace DocView.SchemaGuard;

/// <summary>Multiset comparison catches additions, deletions, changed definitions and unexpected duplicate batches.</summary>
public static class SchemaComparison
{
    /// <summary>Security principals were deferred at import; source and stand identities are intentionally unrelated.</summary>
    public static bool IsSecurityPrincipal(SchemaBatch batch) => batch.Label.StartsWith("CREATE USER ", StringComparison.Ordinal)
        || batch.Label.StartsWith("CREATE ROLE ", StringComparison.Ordinal);

    /// <summary>Returns object labels only, without SQL bodies or literal definitions in diagnostics.</summary>
    public static IReadOnlyList<string> Compare(IReadOnlyList<SchemaBatch> expected, IReadOnlyList<SchemaBatch> actual)
    {
        var left = expected.GroupBy(x => x.Hash).ToDictionary(g => g.Key, g => g.ToArray());
        var right = actual.GroupBy(x => x.Hash).ToDictionary(g => g.Key, g => g.ToArray());
        var differences = new List<string>();
        foreach (string hash in left.Keys.Union(right.Keys).Order(StringComparer.Ordinal))
        {
            var wanted = left.GetValueOrDefault(hash) ?? [];
            var found = right.GetValueOrDefault(hash) ?? [];
            if (wanted.Length > found.Length) differences.Add($"missing/changed: {wanted[0].Label} ({wanted.Length - found.Length})");
            if (found.Length > wanted.Length) differences.Add($"added/changed: {found[0].Label} ({found.Length - wanted.Length})");
        }
        return differences;
    }
}
