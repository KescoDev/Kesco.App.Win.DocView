using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Отложенные метаданные аннотаций и изменения целых действий во владении того же графа страниц с единственным обработчиком.</summary>
public sealed partial class DocumentEditingState
{
    /// <summary>Типизированный предел слоёв страницы; исходный тег формата отдельно принадлежит артефакту.</summary>
    public const int MaximumAnnotationsPerPage = 4096;
    /// <summary>Различные идентификаторы слоёв, удерживаемые текущими метаданными и обеими ветвями истории.</summary>
    public const int MaximumRetainedAnnotations = 65536;
    /// <summary>Предел создаваемого текста в символах UTF-16; кодеки формата дополнительно проверяют закодированные байты.</summary>
    public const int MaximumAnnotationTextCharacters = 64000;
    /// <summary>Предел подписи группы или индекса, а не правило доступа и не предполагаемая кодировка источника.</summary>
    public const int MaximumAnnotationLabelCharacters = 4096;
    /// <summary>Максимум зарезервированных символов строк по наибольшему значению каждого идентификатора в текущем состоянии и истории.</summary>
    public const int MaximumAnnotationCharacters = 8 * 1024 * 1024;
    /// <summary>Осторожный учёт строк до и после изменения в удерживаемой истории аннотаций; вытесняются старейшие действия.</summary>
    public const int MaximumAnnotationHistoryCharacters = 16 * 1024 * 1024;

    private sealed record AnnotationChange(Guid Page, int Index, EditingAnnotation? Before, EditingAnnotation After);
    private readonly Dictionary<Guid, AnnotationPage> annotationPages = [];
    private ImmutableDictionary<Guid, EditingPageAnnotations> annotationSnapshot = ImmutableDictionary<Guid, EditingPageAnnotations>.Empty;
    private long retainedAnnotationCharacters;

    /// <summary>Однократно устанавливает метаданные источника без изменения признака правок и истории отмены, удерживая байты формата вне Domain.</summary>
    /// <remarks>Application calls this only after current authorization and complete selected-page inspection.
    /// Repeated hydration cannot replace an already edited page. Previous page history remains valid because
    /// it never owns this separate source store. Revision advances to invalidate pre-inspection frames.</remarks>
    public bool LoadAnnotations(Guid pageId, EditingAnnotationInspection inspection)
    {
        ArgumentNullException.ThrowIfNull(inspection); var page = pages[Find(pageId)];
        if (annotationPages.ContainsKey(pageId)) return false;
        if (inspection.Marks.IsDefault || inspection.Marks.Length > MaximumAnnotationsPerPage)
            throw new ArgumentException("Invalid annotation inspection.", nameof(inspection));
        var ordinals = new HashSet<int>(); var ids = new HashSet<Guid>();
        foreach (var mark in inspection.Marks)
        {
            ArgumentNullException.ThrowIfNull(mark); mark.Validate();
            if (mark.SourceOrdinal is not { } ordinal || ordinal >= MaximumAnnotationsPerPage || !ordinals.Add(ordinal) || !ids.Add(mark.Id) || mark.IsRemoved)
                throw new ArgumentException("Invalid source annotation identity.", nameof(inspection));
            ValidateNativeCoordinates(page, mark, requireInside: false);
        }
        var existing = ReferencedAnnotations().ToArray();
        var identities = existing.Select(mark => mark.Id).ToHashSet();
        if (inspection.Marks.Any(mark => identities.Contains(mark.Id))) throw new ArgumentException("Duplicate annotation identity.");
        ValidateAnnotationReservation(existing.Concat(inspection.Marks));
        var installed = new AnnotationPage(inspection.Marks, inspection.HasOpaqueContent);
        annotationPages.Add(pageId, installed); annotationSnapshot = annotationSnapshot.Add(pageId, installed.Snapshot(pageId)); revision++;
        return true;
    }

    /// <summary>Признак удержания полных метаданных выбранной страницы; false означает отсутствие загрузки, а не пустой результат.</summary>
    public bool HasLoadedAnnotations(Guid pageId) => annotationPages.ContainsKey(pageId);

    /// <summary>Добавляет один явно созданный маркер, рамку, текст или заметку как одно общее действие отмены.</summary>
    /// <remarks>Application supplies current-user group and rechecks current image/signatures before this call.
    /// Null SourceOrdinal means new content; callers cannot impersonate an original opaque/resource layer.</remarks>
    public bool AddAnnotation(Guid pageId, EditingAnnotation mark)
    {
        ArgumentNullException.ThrowIfNull(mark); mark.Validate(); var page = IncludedPage(pageId); var state = LoadedPage(pageId);
        if (mark.SourceOrdinal is not null || !mark.CanEdit || !mark.IsAuthoringKind || mark.IsRemoved || state.Marks.Count >= MaximumAnnotationsPerPage)
            throw new ArgumentException("Invalid new annotation.", nameof(mark));
        ValidateNativeCoordinates(page, mark, requireInside: true);
        // Однократно фиксируем сохранённую позицию слоя; история использует её повторно и не пересчитывает при повторе действия.
        if (mark.IndexLabel is null) mark = mark with { IndexLabel = EditingAnnotationOrder.Next(state.Marks) };
        var referenced = ReferencedAnnotations().ToArray();
        if (referenced.Any(value => value.Id == mark.Id)) throw new ArgumentException("Duplicate annotation identity.");
        ValidateAnnotationReservation(referenced.Append(mark));
        return Record([], format, [new(pageId, state.Marks.Count, null, mark)]);
    }

    /// <summary>Атомарно заменяет полные метаданные известного слоя, включая ширину линии в отмене и повторе.</summary>
    /// <remarks>Stable source identity/kind/capability/removal state cannot be replaced by UI input. Unchanged
    /// off-page original bounds remain representable; moved/resized geometry must fit the source page.</remarks>
    public bool EditAnnotation(Guid pageId, EditingAnnotation replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement); replacement.Validate(); var page = IncludedPage(pageId); var state = LoadedPage(pageId);
        int index = FindAnnotation(state, replacement.Id); var previous = state.Marks[index];
        if (!previous.CanEdit || previous.IsRemoved || replacement.SourceOrdinal != previous.SourceOrdinal || replacement.Kind != previous.Kind ||
            replacement.CanEdit != previous.CanEdit || replacement.IsRemoved || replacement.IndexLabel != previous.IndexLabel)
            throw new ArgumentException("Source annotation cannot be replaced.", nameof(replacement));
        ValidateNativeCoordinates(page, replacement, requireInside: replacement.Bounds != previous.Bounds);
        if (replacement == previous) return false;
        ValidateAnnotationReservation(ReferencedAnnotations().Append(replacement));
        return Record([], format, [new(pageId, index, previous, replacement)]);
    }

    /// <summary>Явно мягко удаляет зафиксированный набор единым действием; видимость представления намеренно не учитывается.</summary>
    /// <remarks>Opaque layers may only be removed through this explicit current-authorized intent, not through
    /// unsupported decoding, clipping or hidden groups. An opaque whole-page suffix is not a known mark ID.</remarks>
    public bool RemoveAnnotations(Guid pageId, IEnumerable<Guid> targets)
    {
        _ = IncludedPage(pageId); var state = LoadedPage(pageId); ArgumentNullException.ThrowIfNull(targets);
        var selected = targets.Take(MaximumAnnotationsPerPage + 1).ToArray();
        if (selected.Length > MaximumAnnotationsPerPage || selected.Distinct().Count() != selected.Length)
            throw new ArgumentException("Invalid annotation selection.", nameof(targets));
        var indices = state.Marks.Select((mark, index) => (mark.Id, index)).ToDictionary(value => value.Id, value => value.index);
        var changes = ImmutableArray.CreateBuilder<AnnotationChange>();
        foreach (var id in selected)
        {
            if (!indices.TryGetValue(id, out int index)) throw new ArgumentException("Unknown annotation.", nameof(targets));
            var previous = state.Marks[index];
            if (!previous.IsRemoved) changes.Add(new(pageId, index, previous, previous with { IsRemoved = true }));
        }
        return Record([], format, changes.ToImmutable());
    }

    /// <summary>Задаёт явный вывод аннотаций выбранных включённых страниц одним отменяемым действием.</summary>
    public bool SetAnnotationOutput(IEnumerable<Guid> targets, EditingAnnotationOutput output)
    {
        if (!Enum.IsDefined(output)) throw new ArgumentOutOfRangeException(nameof(output));
        return ChangePages(targets, page => page with { AnnotationOutput = output }, includedOnly: true);
    }
    /// <summary>Задаёт явное намерение вывода штампов БД; операция метаданных не создаёт и не удаляет строки и подписи.</summary>
    public bool SetStampOutput(IEnumerable<Guid> targets, EditingStampOutput output)
    {
        if (!Enum.IsDefined(output)) throw new ArgumentOutOfRangeException(nameof(output));
        return ChangePages(targets, page => page with { StampOutput = output }, includedOnly: true);
    }

    /// <summary>Сохраняет идентификаторы обеих ветвей и резерв строк, чтобы последующие отмена и повтор не превысили предел вновь загруженного графа.</summary>
    private IEnumerable<EditingAnnotation> ReferencedAnnotations() => annotationPages.Values.SelectMany(state => state.Marks)
        .Concat(undo.Concat(redo).SelectMany(action => action.AnnotationChanges).SelectMany(change =>
            change.Before is null ? new[] { change.After } : new[] { change.Before, change.After }));

    /// <summary>Резервирует наибольшее достижимое строковое состояние каждого идентификатора; общие строки не копируются в историю многократно.</summary>
    private static void ValidateAnnotationReservation(IEnumerable<EditingAnnotation> source)
    {
        var maximum = new Dictionary<Guid, int>(); long characters = 0;
        foreach (var mark in source)
        {
            int before = maximum.GetValueOrDefault(mark.Id), after = Math.Max(before, mark.Characters);
            if (!maximum.ContainsKey(mark.Id) && maximum.Count >= MaximumRetainedAnnotations)
                throw new ArgumentException("Annotation identity capacity exceeded.");
            maximum[mark.Id] = after; characters += after - before;
            if (characters > MaximumAnnotationCharacters) throw new ArgumentException("Annotation text capacity exceeded.");
        }
    }
    /// <summary>Однократно проверяет исходные единицы; неизменная исходная геометрия вне страницы сохраняется без скрытой обрезки.</summary>
    private static void ValidateNativeCoordinates(EditingPage page, EditingAnnotation mark, bool requireInside)
    {
        if (mark.Bounds is not { } bounds) return;
        if (page.Geometry.Space == EditingCoordinateSpace.Pixels &&
            (bounds.X != Math.Truncate(bounds.X) || bounds.Y != Math.Truncate(bounds.Y) ||
             bounds.Width != Math.Truncate(bounds.Width) || bounds.Height != Math.Truncate(bounds.Height)) ||
            requireInside && !page.Geometry.AllowsCrop(bounds)) throw new ArgumentException("Invalid source annotation bounds.");
    }
    /// <summary>Отклоняет редактирование мягко удалённой страницы до создания изменения.</summary>
    private EditingPage IncludedPage(Guid id) => pages[Find(id)] is { IsIncluded: true } page ? page :
        throw new ArgumentException("Excluded editing page.", nameof(id));
    /// <summary>Отсутствие загрузки требует проверки, а не предположения о пустом наборе аннотаций.</summary>
    private AnnotationPage LoadedPage(Guid id) => annotationPages.TryGetValue(id, out var page) ? page :
        throw new ArgumentException("Annotation page is not inspected.", nameof(id));
    /// <summary>Находит постоянный идентификатор отметки внутри ранее проверенной страницы.</summary>
    private static int FindAnnotation(AnnotationPage state, Guid id)
    {
        int index = state.Marks.FindIndex(mark => mark.Id == id);
        return index >= 0 ? index : throw new ArgumentException("Unknown annotation.", nameof(id));
    }
    /// <summary>После очистки повторов освобождает только метаданные отменённого импорта, отсутствующие в текущем снимке страниц.</summary>
    private void PruneAnnotationPages()
    {
        if (annotationPages.Count == 0) return;
        foreach (var id in annotationPages.Keys.Where(id => !annotationSnapshot.ContainsKey(id)).ToArray()) annotationPages.Remove(id);
    }
    /// <summary>Предоставляет только текущие страницы; метаданные отменённых импортов остаются закрытыми для возможного повтора.</summary>
    private ImmutableDictionary<Guid, EditingPageAnnotations> AnnotationSnapshots() => annotationSnapshot;
    /// <summary>Действующие метаданные единственного обработчика; неизменные снимки страниц повторно используются до собственного изменения.</summary>
    private sealed class AnnotationPage(ImmutableArray<EditingAnnotation> source, bool opaque)
    {
        internal readonly List<EditingAnnotation> Marks = source.ToList();
        private EditingPageAnnotations? snapshot;
        internal void Invalidate() => snapshot = null;
        internal EditingPageAnnotations Snapshot(Guid id) => snapshot ??= new(id, Marks.ToImmutableArray(), opaque,
            Marks.Count != source.Length || !Marks.SequenceEqual(source));
    }
}
