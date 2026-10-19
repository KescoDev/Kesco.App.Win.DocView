namespace DocView.Domain;

/// <summary>Прежнее условие завершённого или незавершённого поиска с согласованным объединением полного условия сотрудников.</summary>
/// <remarks>This is search membership, not a stored status. DIV-013/014 corrupt records retain legacy matches
/// and receive separate diagnostics. Incomplete is the original independent predicate, not the complement.</remarks>
public sealed class DocumentCompletionCriterion : DocumentCriterion
{
    /// <summary>Выбирает условие завершения; false выбирает прежнюю незавершённость без фильтра сотрудников.</summary>
    public bool Completed { get; }
    /// <summary>Фактические авторы подписей, а не сотрудники замещения; пустой набор означает любого автора.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>Каждый выбранный автор должен удовлетворять полному условию завершения; иначе достаточно любого автора.</summary>
    public bool EveryEmployee { get; }
    /// <summary>Фиксирует неизменные идентификаторы сотрудников и отклоняет неподдерживаемые типизированные подфильтры незавершённости.</summary>
    public DocumentCompletionCriterion(bool completed, IReadOnlyList<int>? employees = null, bool everyEmployee = false)
    {
        employees ??= [];
        if (!completed && (employees.Count != 0 || everyEmployee)) throw new ArgumentException("Incomplete has no employee subfilter.");
        Employees = employees.Count == 0 ? [] : new DocumentIdsCriterion(employees).Ids;
        Completed = completed; EveryEmployee = everyEmployee;
    }
}

/// <summary>Независимый поисковый снимок формы, авторов завершения документа и авторов аннулирования каждого изображения.</summary>
/// <remarks>Used by the simulator and rule tests, not to load all production images into the UI.
/// Only type-1 document signatures and type-2 image signatures belong here. Caller collections are copied.
/// This snapshot intentionally accepts damaged legacy states so search can retain them and report integrity errors.</remarks>
public sealed class DocumentCompletionSnapshot
{
    private readonly HashSet<int> completionAuthors;
    private readonly HashSet<int>[] imageAnnulmentAuthors;
    /// <summary>Признак существования физической электронной формы в снимке.</summary>
    public bool HasElectronicForm { get; }
    /// <summary>Любое связанное изображение снимка; также используется искусственным поиском наличия содержимого.</summary>
    public bool HasImages => imageAnnulmentAuthors.Length != 0;
    /// <summary>Отсутствие содержимого независимо от указателя основного изображения.</summary>
    public bool ContentMissing => !HasElectronicForm && imageAnnulmentAuthors.Length == 0;
    /// <summary>Подпись завершения без электронной формы, которую она подписывает.</summary>
    public bool SignatureWithoutForm => !HasElectronicForm && completionAuthors.Count > 0;
    /// <summary>Фиксирует только сведения условий завершения без содержимого подписей и ссылок инфраструктуры.</summary>
    public DocumentCompletionSnapshot(bool hasElectronicForm, IReadOnlyList<int> completionAuthors,
        IReadOnlyList<IReadOnlyList<int>> imageAnnulmentAuthors)
    {
        ArgumentNullException.ThrowIfNull(completionAuthors); ArgumentNullException.ThrowIfNull(imageAnnulmentAuthors);
        if (completionAuthors.Any(x => x <= 0) || imageAnnulmentAuthors.Any(x => x is null || x.Any(id => id <= 0)))
            throw new ArgumentException("Expected positive signature author identities.");
        HasElectronicForm = hasElectronicForm;
        this.completionAuthors = completionAuthors.ToHashSet();
        this.imageAnnulmentAuthors = imageAnnulmentAuthors.Select(x => x.ToHashSet()).ToArray();
    }
    /// <summary>Проверяет исходную принадлежность завершённым и незавершённым, кроме согласованной группировки условий сотрудников.</summary>
    /// <remarks>Empty image collections preserve legacy universal quantification. With no employee restriction,
    /// different authors may annul different images; a specific author must have annulled every image.</remarks>
    public bool Matches(DocumentCompletionCriterion criterion)
    {
        if (!criterion.Completed) return HasElectronicForm ? completionAuthors.Count == 0 : imageAnnulmentAuthors.Any(x => x.Count == 0);
        bool By(int author) => completionAuthors.Contains(author) || !HasElectronicForm && imageAnnulmentAuthors.All(x => x.Contains(author));
        if (criterion.Employees.Count == 0) return completionAuthors.Count > 0 || !HasElectronicForm && imageAnnulmentAuthors.All(x => x.Count > 0);
        return criterion.EveryEmployee ? criterion.Employees.All(By) : criterion.Employees.Any(By);
    }
}
