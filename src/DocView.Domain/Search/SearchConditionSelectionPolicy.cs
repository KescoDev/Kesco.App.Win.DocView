namespace DocView.Domain;

/// <summary>Исходные идентичность условия и защищённое состояние, заимствованные чистыми правилами выбора.</summary>
/// <param name="Index">Position in the exact draft snapshot; not valid after publication of another revision.</param>
/// <param name="Name">Exact contract name retained by the original XML option.</param>
/// <param name="Fixed">Whether explicit or dependent mutation of this node is prohibited.</param>
/// <param name="Separate">Original effective value; absence has the legacy default true.</param>
public sealed record SearchConditionSnapshot(int Index, string Name, bool Fixed, bool Separate);
/// <summary>Одно итоговое изменение Separate существующего параметра, применяемое только с полным принятым переходом.</summary>
public sealed record SearchSeparateChange(int Index, bool Value);
/// <summary>Причина невозможности изменить исходный черновик переходом выбора.</summary>
public enum SearchSelectionProblem
{
    /// <summary>Принятое изменение либо точное отсутствие изменений.</summary>
    None,
    /// <summary>Отрицание целого условия конфликтует с добавляемым условием.</summary>
    Conflict,
    /// <summary>Действие удалило бы или изменило защищённый узел.</summary>
    Fixed,
    /// <summary>Полный кандидат превышает ограниченное число параметров редактора.</summary>
    Capacity
}
/// <summary>Неизменные инструкции атомарной правки черновика; отклонённые переходы не содержат изменений.</summary>
/// <remarks>The XML adapter owns tree mutation/serialization. The controller owns revision checks and publication.
/// A problem identifies a contract name, never SQL or condition values. Empty instructions preserve exact source text.</remarks>
public sealed record SearchSelectionTransition(IReadOnlyList<string> Add, IReadOnlyList<int> Remove,
    IReadOnlyList<SearchSeparateChange> Separate, SearchSelectionProblem Problem, string? ProblemCondition)
{
    /// <summary>Признак изменения любого узла или действующего признака этим принятым переходом.</summary>
    public bool Changes => Problem == SearchSelectionProblem.None && (Add.Count + Remove.Count + Separate.Count > 0);
}

/// <summary>Сохраняет прежние зависимости флажков и область содержимого без частичных изменений и изменения постоянных узлов.</summary>
/// <remarks>Called only for an explicit selection action, not query import. No XML, provider or UI dependency.
/// Operations are bounded to 128 source nodes and the explicit 93-rule graph; callers own scheduling/cancellation.
/// NegativeValue metadata is intentionally not a veto: distinct employees/forms may satisfy both conditions.</remarks>
public static class SearchConditionSelectionPolicy
{
    /// <summary>Планирует включение или удаление и все зависимые изменения Separate либо отклоняет действие целиком.</summary>
    /// <param name="source">Borrowed original immutable option states; unknown nodes are never removed implicitly.</param>
    /// <param name="name">Exact audited contract to toggle, including summary-only dependent fields.</param>
    /// <param name="selected">Requested checkbox state, independent of the View's current control state.</param>
    public static SearchSelectionTransition Plan(IReadOnlyList<SearchConditionSnapshot> source, string name, bool selected)
    {
        ArgumentNullException.ThrowIfNull(source);
        var rule = SearchConditionRules.Find(name) ?? throw new ArgumentException("Unknown selection contract.", nameof(name));
        if (source.Count > 128 || source.Any(x => x.Index < 0 || x.Name.Length is < 1 or > 128) ||
            source.Select(x => x.Index).Distinct().Count() != source.Count)
            throw new ArgumentException("Invalid selection snapshot.", nameof(source));

        bool exists = source.Any(x => x.Name == name);
        if (selected == exists) return Result();
        var additions = new List<string>(); var removals = new List<int>();
        if (selected)
        {
            // Явно включённой зависимости нужны настоящий владелец и соседние поля, а не отдельный осиротевший узел XML.
            while (rule.Main is { } main) rule = SearchConditionRules.Find(main)!;
            AddFamily(rule.Name);
            AddFamily(name);
            for (int i = 0; i < additions.Count; i++)
                if (SearchConditionRules.Find(additions[i])!.SeparateWith is { } required) AddFamily(required);
            if (source.Count + additions.Count > 128) return Result(SearchSelectionProblem.Capacity, name);
            var candidateNames = source.Select(x => x.Name).Concat(additions).Distinct(StringComparer.Ordinal).ToArray();
            foreach (string added in additions)
            foreach (string other in candidateNames)
                if (other != added && (SearchConditionRules.Find(added)!.Negative.Contains(other, StringComparer.Ordinal) ||
                    SearchConditionRules.Find(other)?.Negative.Contains(added, StringComparer.Ordinal) == true))
                    return Result(SearchSelectionProblem.Conflict, other);
        }
        else
        {
            var names = new HashSet<string>(StringComparer.Ordinal); RemoveFamily(name);
            foreach (var option in source.Where(x => names.Contains(x.Name)))
            {
                if (option.Fixed) return Result(SearchSelectionProblem.Fixed, option.Name);
                removals.Add(option.Index);
            }
            void RemoveFamily(string item)
            {
                if (!names.Add(item)) return;
                foreach (var child in SearchConditionRules.Children(item)) RemoveFamily(child.Name);
            }
        }
        var separate = new List<SearchSeparateChange>();
        var removed = removals.ToHashSet();
        var changedPresence = additions.Concat(source.Where(x => removed.Contains(x.Index)).Select(x => x.Name))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var option in source.Where(x => !removed.Contains(x.Index)))
        {
            if (SearchConditionRules.Find(option.Name)?.SeparateWith is not { } content || !changedPresence.Contains(content)) continue;
            bool target = additions.Contains(content, StringComparer.Ordinal) ||
                source.Any(x => x.Name == content && !removed.Contains(x.Index));
            if (option.Separate == target) continue;
            if (option.Fixed) return Result(SearchSelectionProblem.Fixed, option.Name);
            separate.Add(new(option.Index, target));
        }
        return new(Array.AsReadOnly(additions.ToArray()), Array.AsReadOnly(removals.ToArray()),
            Array.AsReadOnly(separate.ToArray()), SearchSelectionProblem.None, null);

        void AddFamily(string item)
        {
            if (source.Any(x => x.Name == item) || additions.Contains(item, StringComparer.Ordinal)) return;
            additions.Add(item);
            foreach (var child in SearchConditionRules.Children(item)) AddFamily(child.Name);
        }
    }

    private static SearchSelectionTransition Result(SearchSelectionProblem problem = SearchSelectionProblem.None, string? name = null) =>
        new(Array.AsReadOnly(Array.Empty<string>()), Array.AsReadOnly(Array.Empty<int>()),
            Array.AsReadOnly(Array.Empty<SearchSeparateChange>()), problem, name);
}
