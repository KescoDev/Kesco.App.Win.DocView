using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Искусственные сведения типов каталога с явным родителем иерархии, независимым от WPF.</summary>
public sealed record SimulatedCatalogType(int Id, int? Parent, string Caption, bool SynonymGroup = false);
/// <summary>Разрешённая искусственная строка с независимыми лицом, датой и защитой для операций каталога.</summary>
public sealed record SimulatedCatalogDocument(CatalogDocument Row, IReadOnlyList<int> People, IReadOnlyList<DateTime> ArchivedAt, byte Protection = 0)
{
    /// <summary>Отдельная исходная дата сохранения документа; неизвестность при активном фильтре вызывает отказ вместо угадывания по изображениям.</summary>
    public DateTime? SavedAt { get; init; }
}

/// <summary>Адаптер каталога только стенда с точными зафиксированными настройками, постраничными данными и атомарной выдачей разрешений через копирование и публикацию.</summary>
/// <remarks>Does not emulate SQL collation, SQL triggers or production stamp permission. One gate owns
/// mutable preferences/rights. Fault hooks run before publication; cancellation then leaves state unchanged.
/// Presentation owns tasks and lifetime; the store owns/disposes its semaphore.</remarks>
public sealed partial class SimulatedCatalogStore : ICatalogReader, ILookupReader, ICatalogSettingsStore, ICatalogShareStore, ICatalogOriginalPathResolver, IDisposable
{
    private readonly IReadOnlyList<SimulatedCatalogDocument> documents;
    private readonly IReadOnlyList<SimulatedCatalogType> types;
    private readonly IReadOnlyDictionary<LookupKind, IReadOnlyList<LookupEntry>> lookups;
    private readonly IReadOnlySet<int> physicalPeople;
    private readonly TimeProvider time;
    // Serializes settings CAS and grant copy/publish against reads of those same invariants.
    private readonly SemaphoreSlim gate = new(1, 1);
    private HashSet<(int DocumentId, int RecipientId)> rights = [];
    private IReadOnlyList<(int DocumentId, int RecipientId, byte Type)> existingRights = [];
    private IReadOnlyList<(int Basis, int Result)> links = [];
    private IReadOnlyList<SimulatedDocumentLink> pairLinkFacts = [];
    private CatalogPreferences? preferences;
    /// <summary>Необязательный однозначный барьер отмены или ошибки до видимости любого имитируемого изменения.</summary>
    public Func<CancellationToken, Task>? BeforeCommit { get; set; }
    /// <summary>Создаёт явно разрешённый искусственный каталог; отсутствующие наборы справочников намеренно пусты.</summary>
    public SimulatedCatalogStore(IReadOnlyList<SimulatedCatalogDocument> documents, IReadOnlyList<SimulatedCatalogType> types,
        IReadOnlyDictionary<LookupKind, IReadOnlyList<LookupEntry>> lookups, CatalogPreferences? preferences = null,
        IReadOnlySet<int>? physicalPeople = null, TimeProvider? time = null, string pinnedDocuments = "")
    {
        this.documents = documents.Select(x => x with { People = Array.AsReadOnly(x.People.ToArray()), ArchivedAt = Array.AsReadOnly(x.ArchivedAt.ToArray()) }).ToArray();
        this.types = types.ToArray(); this.lookups = lookups.ToDictionary(x => x.Key, x => (IReadOnlyList<LookupEntry>)Array.AsReadOnly(x.Value.ToArray()));
        this.preferences = preferences; pins = preferences is null ? null : new(pinnedDocuments); this.physicalPeople = physicalPeople?.ToHashSet() ?? new HashSet<int>(); this.time = time ?? TimeProvider.System;
    }
    /// <inheritdoc />
    public async Task<CatalogSession?> ReadSessionAsync(CancellationToken token)
    { await gate.WaitAsync(token); try { return new(1, preferences) { CurrentOrganizationCaption = Entries(LookupKind.Person).FirstOrDefault(x => x.Id == preferences?.CurrentOrganizationId)?.Caption }; } finally { gate.Release(); } }
    /// <inheritdoc />
    public async Task<int?> LocateChildAsync(CatalogPath parent, CatalogPath child, CatalogPreferences context, CancellationToken token)
    {
        int offset = 0;
        while (true)
        {
            var page = await ReadChildrenAsync(parent, context, new(offset), token); token.ThrowIfCancellationRequested();
            int index = page.Items.ToList().FindIndex(x => x.Path == child); if (index >= 0) return ((offset + index) / 100) * 100; if (!page.HasMore) return null; offset = checked(offset + 100);
        }
    }
    /// <inheritdoc />
    public async Task<IReadOnlyList<CatalogPath>> ReadRouteAsync(CatalogPath path, CatalogPreferences context, CancellationToken token)
    {
        await gate.WaitAsync(token); try
        {
            Check(context); var ancestors = new List<int>(); int? currentType = path.TypeId; var visited = new HashSet<int>();
            while (currentType is { } next)
            {
                if (!visited.Add(next) || ancestors.Count >= 128) throw new InvalidDataException("Invalid type hierarchy.");
                var type = types.SingleOrDefault(x => x.Id == next);
                if (type is null) { if (ancestors.Count == 0) throw new CatalogPathUnavailableException(); throw new InvalidDataException("Missing type ancestor."); }
                ancestors.Add(next); currentType = type.Parent;
            }
            ancestors.Reverse(); return CatalogRoute.Create(path, context, ancestors);
        }
        finally { gate.Release(); }
    }
    /// <inheritdoc />
    public async Task<CatalogNodePage> ReadChildrenAsync(CatalogPath path, CatalogPreferences context, PageRequest page, CancellationToken token)
    {
        await gate.WaitAsync(token); try
        {
            Check(context); var nodes = new List<(CatalogNode Node, int Level, int Sort)>(); int consumed = path.Order.Length;
            void Types(int? parent, int level)
            {
                foreach (var type in types.Where(x => x.Parent == parent))
                {
                    var descendants = Descendants(type.Id);
                    if (!Eligible(CatalogPath.Root.With(CatalogAxis.Person, path.PersonId ?? 0), context, filterPerson: path.PersonId is not null).Any(x => descendants.Contains(x.Row.TypeId))) continue;
                    int after = path.TypeId is null ? consumed + 1 : consumed;
                    nodes.Add((new(path.With(CatalogAxis.Type, type.Id), type.Caption, type.SynonymGroup ? CatalogNodeKind.SynonymGroup : CatalogNodeKind.Type,
                        types.Any(x => x.Parent == type.Id) || after < context.Order.Length), level, Array.IndexOf(types.ToArray(), type)));
                }
            }
            if (path.Segments.LastOrDefault()?.Axis == CatalogAxis.Type) Types(path.TypeId, 0);
            if (consumed < context.Order.Length)
            {
                if (context.Order[consumed] == 'T') Types(null, 1);
                else
                {
                    var candidates = Eligible(CatalogPath.Root, context).Where(x => path.TypeId is null || x.Row.TypeId == path.TypeId)
                        .SelectMany(x => x.People.Where(id => id != context.CurrentOrganizationId).DefaultIfEmpty(0)).Distinct();
                    foreach (int id in candidates)
                    {
                        string? caption = id == 0 ? context.CurrentOrganizationId is null ? "<лицо не указано>" : $"{Entries(LookupKind.Person).FirstOrDefault(x => x.Id == context.CurrentOrganizationId)?.Caption} <внутренние документы>" : Entries(LookupKind.Person).FirstOrDefault(x => x.Id == id)?.Caption;
                        if (caption is null) continue;
                        var kind = id == 0 ? context.CurrentOrganizationId is null ? CatalogNodeKind.NoPerson : CatalogNodeKind.Internal : physicalPeople.Contains(id) ? CatalogNodeKind.Person : CatalogNodeKind.Organization;
                        nodes.Add((new(path.With(CatalogAxis.Person, id), caption, kind, consumed + 1 < context.Order.Length), 1, 0));
                    }
                }
            }
            var rows = nodes.OrderBy(x => x.Level).ThenBy(x => x.Sort).ThenBy(x => x.Node.Caption, StringComparer.Ordinal).ThenBy(x => x.Node.Path.Value, StringComparer.Ordinal)
                .Skip(page.Offset).Take(page.Size + 1).Select(x => x.Node).ToArray(); return new(rows.Take(page.Size).ToArray(), rows.Length > page.Size);
        }
        finally { gate.Release(); }
    }
    /// <inheritdoc />
    public async Task<CatalogDocumentPage> ReadDocumentsAsync(CatalogPath path, CatalogPreferences context, PageRequest page, CancellationToken token)
    { await gate.WaitAsync(token); try { Check(context); return Page(context.ShowsDocuments(path) ? Eligible(path, context).Select(x => x.Row) : [], page); } finally { gate.Release(); } }
    /// <inheritdoc />
    public Task<CatalogResolution> ResolveAsync(int id, CatalogPath preferred, CatalogPreferences context, CancellationToken token)
        => ResolveOriginalAsync(id, new(preferred.Value), context, token);
    /// <inheritdoc />
    public async Task<DocumentDetails?> ReadDetailsAsync(int id, CatalogPath path, CatalogPreferences context, CancellationToken token)
    {
        await gate.WaitAsync(token); try
        {
            Check(context); var doc = Eligible(path, context).SingleOrDefault(x => x.Row.DocumentId == id); if (doc is null) return null;
            var row = doc.Row; var date = doc.ArchivedAt.FirstOrDefault(); return new(id, row.Title, row.TypeName, row.Number, row.DocumentDate, row.Description, doc.Protection, row.MainImageId, date, date);
        }
        finally { gate.Release(); }
    }
    /// <summary>Явный искусственный граф; читается только запрошенный прямой уровень без предварительной рекурсии.</summary>
    public IReadOnlyList<(int Basis, int Result)> Links
    { get => links; init { links = Array.AsReadOnly(value.ToArray()); pairLinkFacts = Array.AsReadOnly(links.Select((x, i) => new SimulatedDocumentLink(i + 1, x.Basis, x.Result, null, i)).ToArray()); } }
    /// <summary>Явные существующие права стенда любого типа; архивный общий доступ не добавляет тип 8 при наличии другого права.</summary>
    public IReadOnlyList<(int DocumentId, int RecipientId, byte Type)> ExistingRights { get => existingRights; init => existingRights = Array.AsReadOnly(value.ToArray()); }
    /// <inheritdoc />
    public Task<CatalogDocumentPage> ReadLinkedAsync(int id, CatalogLinkDirection direction, PageRequest page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); if (!documents.Any(x => x.Row.DocumentId == id)) return Task.FromResult(new CatalogDocumentPage([], false));
        var related = RelatedIds(id, direction);
        return Task.FromResult(Page(documents.Where(x => related.Contains(x.Row.DocumentId)).Select(x => x.Row), page));
    }
    /// <inheritdoc />
    public Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var rows = Entries(kind).Where(x => x.Caption.Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Caption, StringComparer.Ordinal).ThenBy(x => x.Id).Skip(page.Offset).Take(page.Size + 1).ToArray(); return Task.FromResult(new LookupPage(rows.Take(page.Size).ToArray(), rows.Length > page.Size));
    }
    /// <inheritdoc />
    public async Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected, CancellationToken token)
    {
        await gate.WaitAsync(token); try
        {
            if (preferences != expected) return new(CatalogWriteOutcome.ContextChanged);
            if (!Entries(LookupKind.CurrentOrganization).Any(x => x.Id == (value.CurrentOrganizationId ?? 0))) return new(CatalogWriteOutcome.OrganizationDenied);
            if (BeforeCommit is { } hook) await hook(token); token.ThrowIfCancellationRequested(); preferences = value; pins ??= new(""); return new(CatalogWriteOutcome.Completed, 1);
        }
        finally { gate.Release(); }
    }
    /// <inheritdoc />
    public async Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request, CancellationToken token)
    {
        await gate.WaitAsync(token); try
        {
            if (preferences != request.Preferences) return new(CatalogWriteOutcome.ContextChanged);
            if (!Entries(LookupKind.Employee).Any(x => x.Id == request.RecipientId)) return new(CatalogWriteOutcome.RecipientMissing);
            if (!types.Any(x => x.Id == request.Path.TypeId) || request.Path.PersonId is > 0 && !Entries(LookupKind.Person).Any(x => x.Id == request.Path.PersonId)) return new(CatalogWriteOutcome.PathMissing);
            var copy = new HashSet<(int DocumentId, int RecipientId)>(rights); int count = 0;
            if (request.Preferences.ShowsDocuments(request.Path)) foreach (var doc in Eligible(request.Path, request.Preferences).Where(x => x.Protection == 0))
                if (!existingRights.Any(x => x.DocumentId == doc.Row.DocumentId && x.RecipientId == request.RecipientId) && copy.Add((doc.Row.DocumentId, request.RecipientId))) count++;
            if (BeforeCommit is { } hook) await hook(token); token.ThrowIfCancellationRequested(); rights = copy; return new(CatalogWriteOutcome.Completed, count);
        }
        finally { gate.Release(); }
    }
    /// <summary>Наблюдаемые разрешения имитатора типа 8, отдельные от личности оператора и рабочей принадлежности.</summary>
    public IReadOnlyCollection<(int DocumentId, int RecipientId)> Grants => rights.ToArray();
    private IReadOnlyList<LookupEntry> Entries(LookupKind kind) => lookups.GetValueOrDefault(kind) ?? [];
    private void Check(CatalogPreferences context) { if (preferences != context) throw new InvalidOperationException("Catalog context changed; refresh required."); }
    /// <summary>Использует посещённые идентификаторы, завершая повреждённые искусственные циклы типов без рекурсивной загрузки документов.</summary>
    private HashSet<int> Descendants(int id)
    { var result = new HashSet<int>(); var pending = new Queue<int>(); if (types.Any(x => x.Id == id)) pending.Enqueue(id); while (pending.TryDequeue(out int next)) if (result.Add(next)) foreach (var child in types.Where(x => x.Parent == next)) pending.Enqueue(child.Id); return result; }
    private IEnumerable<SimulatedCatalogDocument> Eligible(CatalogPath path, CatalogPreferences context, bool filterPerson = true)
    {
        DateTime now = time.GetUtcNow().UtcDateTime; DateTime docFrom = From(context.DocumentDateFilter, now), archiveFrom = From(context.ArchiveDateFilter, now);
        var accepted = path.TypeId is { } type ? context.IncludeSublevels ? Descendants(type) : new HashSet<int> { type } : null;
        return documents.Where(x => (context.CurrentOrganizationId is null || x.People.Contains(context.CurrentOrganizationId.Value))
            && (context.DocumentDateFilter == 0 || x.Row.DocumentDate >= docFrom) && (context.ArchiveDateFilter == 0 || x.ArchivedAt.Any(d => d >= archiveFrom))
            && (!filterPerson || path.PersonId is null || path.PersonId > 0 && x.People.Contains(path.PersonId.Value) || path.PersonId == 0 && !x.People.Any(p => p != context.CurrentOrganizationId))
            && (accepted is null || accepted.Contains(x.Row.TypeId)));
    }
    /// <summary>Календарный аналог Filter2Date; серверный UTC имитируется внедрённым TimeProvider.</summary>
    private static DateTime From(int filter, DateTime now)
    {
        var month = new DateTime(now.Year, now.Month, 1); return filter switch { 1 => month.AddMonths(-((now.Month - 1) % 3)), 2 => month.AddMonths(-3 - ((now.Month - 1) % 3)), 3 => month, 4 => month.AddMonths(-1), 5 => new(now.Year, 1, 1), 6 => new(now.Year - 1, 1, 1), _ => DateTime.MinValue };
    }
    private static CatalogDocumentPage Page(IEnumerable<CatalogDocument> rows, PageRequest page)
    { var items = SimulatedDocumentOrder.Catalog(rows, page.Sort).Skip(page.Offset).Take(page.Size + 1).ToArray(); return new(items.Take(page.Size).ToArray(), items.Length > page.Size); }
    /// <inheritdoc />
    public void Dispose() => gate.Dispose();
}
