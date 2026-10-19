using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Сохранённое найденное одного искусственного оператора; имитирует атомарную замену без реальной БД и WPF.</summary>
/// <remarks>Owns its in-memory document catalog and result set. One semaphore protects read/write snapshots;
/// a replacement is built separately and published only after the cancellation check. No schema or production
/// authorization is simulated. Tests may inject a pre-commit failure; callers own and await all tasks.</remarks>
public sealed partial class SimulatedFoundSearchStore : IFoundSearchStore, IFoundResultEditor
{
    /// <inheritdoc />
    public async Task<FoundSearchReceipt?> RemoveAsync(int documentId, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var next = new HashSet<int>(found); next.Remove(documentId);
            await beforeCommit(token).ConfigureAwait(false); token.ThrowIfCancellationRequested(); found = next;
            return new(found.Count, found.Count(id => documents[id].ContentMissing), found.Count(id => documents[id].SignatureWithoutForm));
        }
        finally { gate.Release(); }
    }
    // Protects atomic publication of the found set and consistent page snapshots.
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly IReadOnlyDictionary<int, FoundDocument> documents;
    private readonly Func<CancellationToken, Task> beforeCommit;
    private readonly IReadOnlyDictionary<int, HashSet<int>> visibleWork;
    private readonly int currentEmployeeId;
    private readonly IReadOnlyDictionary<int, SimulatedDistributionEvent[]> distributionEvents;
    private readonly IReadOnlyDictionary<int, (string Title, string Number, string EnglishType)> textCopies;
    private readonly IReadOnlyDictionary<int, DocumentCompletionSnapshot> completionSnapshots;
    private readonly SimulatedFreeSearch freeSearch;
    private readonly IReadOnlyDictionary<int, string> descriptions;
    private readonly SimulatedTypeCatalog? typeCatalog;
    private readonly IReadOnlyDictionary<int, int> documentTypes;
    private readonly IReadOnlyDictionary<int, SimulatedPrintedForm[]> printedForms;
    private readonly IReadOnlyDictionary<int, int[]> imageStorages;
    private readonly SimulatedStorageCatalog? storageCatalog;
    private readonly IReadOnlyDictionary<int, SimulatedImageMetadata[]> imageMetadata;
    private readonly IReadOnlyDictionary<int, SimulatedSearchMessage[]> messages;
    private readonly IReadOnlyDictionary<int, SimulatedFormFinancialFacts> formFinancialFacts;
    private readonly SimulatedDocumentLinkSearch links;
    private readonly IReadOnlyDictionary<int, SimulatedSignatureSearchFacts> signatureFacts;
    private readonly SimulatedPersonSearch people;
    private HashSet<int> found = [];

    /// <summary>Создаёт изолированный каталог, снимки видимой работы и распространения и необязательный обработчик ошибки до фиксации.</summary>
    /// <remarks>visibleWork emulates already-filtered view rows, not production permission rules.
    /// Memberships and distribution events are copied and owned by this store; the caller supplies authorized rows.
    /// currentEmployeeId resolves the dynamic work criterion independently of explicit employees.
    /// Documents supply raw title/number; optional English type names are keyed by document ID. Search copies
    /// emulate stored RL fields and are prepared once, not rebuilt for every query.
    /// Completion searches require supplied immutable snapshots for candidate documents; their facts also
    /// derive integrity diagnostics. Missing snapshots are fixture errors, never assumed completed documents.
    /// Optional descriptions are copied; unspecified descriptions are empty, as in the base synthetic fixture.
    /// Type searches require an explicit hierarchy and document-to-type mapping; a missing fixture is an error.
    /// Printed-form facts are copied per document; unspecified entries have no printed forms in the synthetic catalog.
    /// Storage searches require explicit authorized per-image storage facts (zero means unassigned), including
    /// empty arrays for documents without images. Descendant searches also require a supplied storage catalog.
    /// Metadata searches use imageMetadata instead of imageStorages, deriving placements from the same owned rows
    /// so size/pages/format/audit and storage cannot accidentally match different images.
    /// Messages supply per-view visibility and hierarchy flags on each immutable row. Missing entries mean no messages.
    /// Form/financial predicates require explicit facts for every candidate document; missing fixtures are errors,
    /// never assumed absence. Links are copied into adjacency lists; type facts also cover visible linked documents.</remarks>
    public SimulatedFoundSearchStore(IEnumerable<FoundDocument> documents, Func<CancellationToken, Task>? beforeCommit = null,
        IEnumerable<(int DocumentId, int EmployeeId)>? visibleWork = null, int currentEmployeeId = 1,
        IEnumerable<SimulatedDistributionEvent>? distributionEvents = null, IReadOnlyDictionary<int, string>? englishTypeNames = null,
        IReadOnlyDictionary<int, DocumentCompletionSnapshot>? completionSnapshots = null,
        IEnumerable<(string Native, string English)>? additionalSearchTypes = null,
        IReadOnlyDictionary<int, string>? descriptions = null,
        IEnumerable<SimulatedDocumentType>? typeCatalog = null, IReadOnlyDictionary<int,int>? documentTypes = null,
        IReadOnlyDictionary<int, IReadOnlyList<SimulatedPrintedForm>>? printedForms = null,
        IReadOnlyDictionary<int, IReadOnlyList<int>>? imageStorages = null, IEnumerable<SimulatedStorage>? storageCatalog = null,
        IReadOnlyDictionary<int, IReadOnlyList<SimulatedImageMetadata>>? imageMetadata = null,
        IEnumerable<SimulatedSearchMessage>? messages = null,
        IReadOnlyDictionary<int, SimulatedFormFinancialFacts>? formFinancialFacts = null,
        IEnumerable<SimulatedSearchDocumentLink>? links = null,
        IReadOnlyDictionary<int, SimulatedSignatureSearchFacts>? signatureFacts = null,
        IEnumerable<(int DocumentId, int PersonId)>? personLinks = null, IEnumerable<SimulatedSearchPerson>? people = null,
        IEnumerable<SimulatedPersonCatalogNode>? personThemes = null, IEnumerable<SimulatedPersonCatalogNode>? businessProjects = null)
    {
        if (currentEmployeeId <= 0) throw new ArgumentOutOfRangeException(nameof(currentEmployeeId));
        this.completionSnapshots = completionSnapshots?.ToDictionary(x => x.Key, x => x.Value) ?? [];
        this.documents = documents.Select(row => this.completionSnapshots.TryGetValue(row.DocumentId, out var snapshot)
            ? row with { ContentMissing = snapshot.ContentMissing, SignatureWithoutForm = snapshot.SignatureWithoutForm } : row).ToDictionary(x => x.DocumentId);
        this.beforeCommit = beforeCommit ?? (_ => Task.CompletedTask);
        this.currentEmployeeId = currentEmployeeId;
        this.visibleWork = (visibleWork ?? []).GroupBy(x => x.EmployeeId).ToDictionary(x => x.Key, x => x.Select(row => row.DocumentId).ToHashSet());
        this.distributionEvents = (distributionEvents ?? []).GroupBy(x => x.DocumentId).ToDictionary(x => x.Key, x => x.ToArray());
        textCopies = this.documents.ToDictionary(x => x.Key, x => (DocumentSearchEquivalence.Normalize(x.Value.Title.Trim(' ')),
            DocumentSearchEquivalence.Normalize(x.Value.Number.Trim(' ')), englishTypeNames?.GetValueOrDefault(x.Key) ?? ""));
        freeSearch = new(this.documents, textCopies, additionalSearchTypes);
        this.descriptions = descriptions?.ToDictionary(x => x.Key, x => x.Value) ?? [];
        this.typeCatalog = typeCatalog is null ? null : new(typeCatalog);
        this.documentTypes = documentTypes?.ToDictionary(x => x.Key, x => x.Value) ?? [];
        this.printedForms = printedForms?.ToDictionary(x => x.Key, x => x.Value.ToArray()) ?? [];
        if (imageStorages is not null && imageMetadata is not null) throw new ArgumentException("Supply one consistent image fixture.");
        this.imageMetadata = imageMetadata?.ToDictionary(x => x.Key, x => x.Value.ToArray()) ?? [];
        if (this.imageMetadata.Values.SelectMany(x => x).Any(x => x.Format is not (StoredImageFormatSelection.Tiff or StoredImageFormatSelection.Pdf)))
            throw new ArgumentException("Database image fixtures must use TIF/PDF.", nameof(imageMetadata));
        this.imageStorages = imageStorages?.ToDictionary(x => x.Key, x => x.Value.ToArray()) ??
            this.imageMetadata.ToDictionary(x => x.Key, x => x.Value.Select(row => row.StorageId).ToArray());
        this.storageCatalog = storageCatalog is null ? null : new(storageCatalog);
        this.messages = (messages ?? []).GroupBy(x => x.DocumentId).ToDictionary(x => x.Key, x => x.ToArray());
        this.formFinancialFacts = formFinancialFacts?.ToDictionary(x => x.Key, x => x.Value) ?? [];
        this.links = new(links ?? []);
        this.signatureFacts = signatureFacts?.ToDictionary(x => x.Key, x => x.Value) ?? [];
        this.people = new(personLinks ?? [], people ?? [], personThemes, businessProjects);
    }
    /// <inheritdoc />
    public Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token) =>
        SearchCriteriaAsync(new([new DocumentIdsCriterion(request.DocumentIds)], request.Mode), token);

    /// <inheritdoc />
    public async Task<FoundSearchReceipt?> SearchCriteriaAsync(FoundCriteriaSearch request, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var matches = MatchCriteria(request, token);
            var next = new HashSet<int>(found);
            switch (request.Mode)
            {
                case FoundSearchMode.Replace: next = matches; break;
                case FoundSearchMode.Intersect: next.IntersectWith(matches); break;
                case FoundSearchMode.Add: next.UnionWith(matches); break;
            }
            await beforeCommit(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested(); found = next;
            return new(found.Count, found.Count(id => documents[id].ContentMissing), found.Count(id => documents[id].SignatureWithoutForm));
        }
        finally { gate.Release(); }
    }
    /// <summary>Проверяет одинаковые неизменные сведения стенда для записи и чтения сохранённых запросов.</summary>
    /// <remarks>Called only while gate is held; returns an owned set and never changes Found membership.</remarks>
    private HashSet<int> MatchCriteria(FoundCriteriaSearch request, CancellationToken token)
    {
        var matches = documents.Keys.ToHashSet();
        bool imageGroupApplied = false;
        static bool IsImageGroup(DocumentCriterion item) => item is ImageRangeCriterion or ImageFormatCriterion or ImageActorCriterion or ImageDateCriterion or ImageStorageCriterion { Excluded: false };
        foreach (var criterion in request.Criteria)
        {
            token.ThrowIfCancellationRequested();
            if (IsImageGroup(criterion))
            {
                if (imageGroupApplied) continue;
                var matcher = SimulatedImageMetadataSearch.Compile(request.Criteria.Where(IsImageGroup).ToArray(),storageCatalog);
                matches.RemoveWhere(id => imageMetadata.TryGetValue(id,out var images)
                    ? !images.Any(row => matcher(row.StorageId,row))
                    : !imageStorages[id].Any(storageId => matcher(storageId,null)));
                imageGroupApplied = true;
                continue;
            }
            if (criterion is DocumentIdsCriterion ids)
            {
                if (ids.RequireAll && ids.Ids.Count > 1) matches.Clear();
                else matches.IntersectWith(ids.Ids);
            }
            else if (criterion is MessageSearchCriterion message)
            {
                matches.RemoveWhere(id => !(messages.GetValueOrDefault(id) ?? []).Any(row => row.Matches(message)));
            }
            else if (criterion is SignatureSearchCriterion signature)
            {
                matches.RemoveWhere(id => !signatureFacts[id].Matches(signature));
            }
            else if (criterion is PersonSearchCriterion person)
            {
                var matcher = people.Compile(person);
                matches.RemoveWhere(id => !matcher(id));
            }
            else if (criterion is DocumentRelationCriterion relation)
            {
                matches.IntersectWith(links.Resolve(relation));
            }
            else if (criterion is LinkedDocumentTypeCriterion linkedType)
            {
                var types = linkedType.Types is null ? null : (typeCatalog ?? throw new InvalidOperationException("Missing synthetic type catalog.")).Resolve(linkedType.Types);
                matches.RemoveWhere(id => links.Neighbors(id, linkedType.Basis).Any(linked =>
                    types is null || types.Contains(documentTypes[linked])) != linkedType.Exists);
            }
            else if (criterion is RecordedEditorCriterion or FormAmountCriterion or PaymentDateCriterion or ContractCuratorCriterion or AccountingDocumentCriterion or AccountingPostingCriterion or FinancialOperationCriterion)
            {
                matches.RemoveWhere(id => !formFinancialFacts[id].Matches(criterion));
            }
            else if (criterion is DocumentWorkCriterion work)
            {
                if (visibleWork.TryGetValue(work.EmployeeId ?? currentEmployeeId, out var workIds)) matches.IntersectWith(workIds);
                else matches.Clear();
            }
            else if (criterion is DocumentTextCriterion text)
            {
                string searchCopy = DocumentSearchEquivalence.Normalize(text.Value);
                matches.RemoveWhere(id => !MatchesText(documents[id], textCopies[id], text, searchCopy));
            }
            else if (criterion is DocumentCompletionCriterion completion)
            {
                matches.RemoveWhere(id => !completionSnapshots[id].Matches(completion));
            }
            else if (criterion is FreeSearchCriterion free)
            {
                matches.IntersectWith(freeSearch.Match(free));
            }
            else if (criterion is DocumentDescriptionCriterion description)
            {
                matches.RemoveWhere(id =>
                {
                    string value = descriptions.GetValueOrDefault(id) ?? "";
                    bool Contains(string term) => value.Contains(term, StringComparison.OrdinalIgnoreCase);
                    return !(description.RequireAll ? description.Terms.All(Contains) : description.Terms.Any(Contains));
                });
            }
            else if (criterion is DocumentTypeCriterion type)
            {
                var typeIds = (typeCatalog ?? throw new InvalidOperationException("Missing synthetic type catalog.")).Resolve(type);
                matches.RemoveWhere(id => !typeIds.Contains(documentTypes[id]));
            }
            else if (criterion is PrintedFormCriterion form)
            {
                matches.RemoveWhere(id => !SimulatedPrintedFormSearch.Matches(printedForms.GetValueOrDefault(id) ?? [], form));
            }
            else if (criterion is ImageStorageCriterion storage)
            {
                matches.RemoveWhere(id =>
                {
                    var locations = imageStorages[id];
                    return locations.Length == 0 || locations.Any(x => storage.StorageId == 0 ? x != 0 : x == storage.StorageId);
                });
            }
            else if (criterion is IncomingFaxCriterion)
            {
                matches.RemoveWhere(id => !(distributionEvents.GetValueOrDefault(id) ?? [])
                    .Any(e => e.Channel == ImageDistributionChannel.Fax && !e.Outgoing));
            }
            else if (criterion is DocumentContentCriterion content)
            {
                matches.RemoveWhere(id => (content.Kind == DocumentContentKind.ElectronicForm
                    ? completionSnapshots[id].HasElectronicForm : completionSnapshots[id].HasImages) != content.Exists);
            }
            else if (criterion is ImageDistributionCriterion distribution)
            {
                var matcher = new SimulatedDistributionMatcher(distribution);
                matches.RemoveWhere(id => !matcher.Matches(distributionEvents.TryGetValue(id, out var events) ? events : []));
            }
            else matches.RemoveWhere(id => !Matches(documents[id], criterion));
        }
        return matches;
    }
    /// <summary>Использует подготовленные поисковые копии явных метаданных и неизменные имена для прежней подстановки пустого заголовка.</summary>
    private static bool MatchesText(FoundDocument document, (string Title, string Number, string EnglishType) copies,
        DocumentTextCriterion criterion, string searchCopy)
    {
        if (criterion.Value.Length == 0)
            return criterion.Field == DocumentTextField.Title ? copies.Title.Length > 0 : document.Number.TrimEnd(' ').Length == 0;
        bool Match(string text, string value) => criterion.Position switch
        {
            DocumentTextPosition.Contains => text.Contains(value, StringComparison.OrdinalIgnoreCase),
            DocumentTextPosition.Prefix => text.StartsWith(value, StringComparison.OrdinalIgnoreCase),
            _ => text.StartsWith(value, StringComparison.OrdinalIgnoreCase) || text.EndsWith(value, StringComparison.OrdinalIgnoreCase)
        };
        if (criterion.Field == DocumentTextField.Number) return Match(copies.Number, searchCopy);
        return Match(copies.Title, searchCopy) || copies.Title.Length == 0 &&
            (Match(document.TypeName, criterion.Value) || Match(copies.EnglishType, criterion.Value));
    }

    /// <summary>Имитирует только поддерживаемые условия; рабочие права и правила сравнения не моделируются.</summary>
    private static bool Matches(FoundDocument document, DocumentCriterion criterion) => criterion switch
    {
        DocumentIdsCriterion ids => ids.RequireAll ? ids.Ids.All(id => id == document.DocumentId) : ids.Ids.Contains(document.DocumentId),
        DocumentDateCriterion { Missing: true } => document.DocumentDate is null,
        DocumentDateCriterion date => document.DocumentDate is { } value &&
            (date.From is null || value >= date.From) && (date.Until is null || value < date.Until),
        _ => throw new ArgumentException("Unsupported synthetic criterion.", nameof(criterion))
    };
    /// <inheritdoc />
    public async Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var rows = found.Order().Skip(page.Offset).Take(page.Size + 1).Select(id => documents[id])
                .Select(document => document.Title.TrimEnd(' ').Length == 0 ? document with { Title = document.TypeName } : document).ToArray();
            return new(rows.Take(page.Size).ToArray(), rows.Length > page.Size);
        }
        finally { gate.Release(); }
    }
}
