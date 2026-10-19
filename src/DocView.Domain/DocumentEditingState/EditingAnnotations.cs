using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Явное намерение сохранённого слоя, независимое от видимости и выбора отдельного окна.</summary>
/// <remarks>Used by the editing graph and later output preparation. Intent is not proof that a native writer
/// can preserve/burn a particular source. Unknown content must not be silently dropped to satisfy the choice.</remarks>
public enum EditingAnnotationOutput
{
    /// <summary>Сохранить исходные слои, включая скрытое и непрозрачное для редактора содержимое.</summary>
    Keep,
    /// <summary>Явно включить слои в содержимое страницы; адаптер сначала обязан подтвердить точность.</summary>
    Burn,
    /// <summary>Явное необратимое удаление с проверкой текущего разрешения слоя приложения.</summary>
    Remove
}

/// <summary>Прежние варианты вывода штампов БД; у штампов нет отдельного файлового варианта Keep.</summary>
public enum EditingStampOutput
{
    /// <summary>Включить разрешённое оформление штампа в подготовленное содержимое страницы.</summary>
    Burn,
    /// <summary>Явно исключить оформление штампа из вывода.</summary>
    Remove
}

/// <summary>Виды слоёв предметной модели; данные формата и ресурсы оформления остаются в исходном артефакте.</summary>
public enum EditingAnnotationKind
{
    /// <summary>Содержимое сохраняется, но не может быть точно представлено редактируемыми метаданными.</summary>
    Opaque,
    /// <summary>Исходная геометрия линий и произвольных штрихов сохраняется без предложения неполного редактирования стиля.</summary>
    Line,
    /// <summary>Исходное встроенное изображение сохраняется в принадлежащем владельцу артефакте, а не состоянии отмены.</summary>
    Image,
    /// <summary>Залитый прямоугольник, созданный командой маркера.</summary>
    Marker,
    /// <summary>Контурный прямоугольник с явными цветом и толщиной.</summary>
    Frame,
    /// <summary>Набранный текст с цветом и шрифтом.</summary>
    Text,
    /// <summary>Текст с фоном и рамкой, сохраняющий оба цвета и ширину линии.</summary>
    Note,
    /// <summary>Другое поддерживаемое оформление источника только для чтения; редактируемая замена не выдумывается.</summary>
    Other
}

/// <summary>Переносимый выбор шрифта автора в пунктах; ресурсами шрифта интерфейса и системы не владеет.</summary>
/// <remarks>Verified legacy LOGFONTA/GetFont treats positive lfHeight as point size. Native adapters retain
/// unrepresented source flags independently; this value must never be used to overwrite opaque fonts.</remarks>
public sealed record EditingAnnotationFont(string Family, double PointSize, int Weight = 400,
    bool Italic = false, bool Underline = false, bool Strikeout = false)
{
    /// <summary>Отклоняет чрезмерные имена и неконечные размеры до удержания стиля и создания системных ресурсов.</summary>
    public void Validate()
    {
        if (string.IsNullOrEmpty(Family) || Family.Length > 256 || Family.Contains('\0') ||
            !double.IsFinite(PointSize) || PointSize is <= 0 or > 4096 || Weight is < 0 or > 1000)
            throw new ArgumentException("Invalid annotation font.");
    }
}

/// <summary>Полный отменяемый стиль; цвета упакованы в ARGB, ширина линии задаётся в исходных единицах страницы.</summary>
public sealed record EditingAnnotationStyle(uint PrimaryColor, uint SecondaryColor, double LineWidth = 0,
    EditingAnnotationFont? Font = null)
{
    /// <summary>Проверяет контракт метаданных без поиска шрифта компьютера и рисования пикселей.</summary>
    public void Validate()
    {
        if (!double.IsFinite(LineWidth) || LineWidth < 0) throw new ArgumentException("Invalid annotation line width.");
        Font?.Validate();
    }
}

/// <summary>Переносимые метаданные постоянного слоя, отдельные от выбора, фильтров представления и принадлежащих владельцу исходных байтов.</summary>
/// <remarks>SourceOrdinal locates the original layer within this page's immutable artifact; it is not a DB ID
/// or authority. Null denotes a new layer. Group/IndexLabel are preserved display/order metadata, never access
/// tokens. Opaque/read-only layers may lack geometry/style/text but always retain their original identity.
/// Soft removal is explicit and reversible. Text/labels must never be logged or sent in diagnostic callbacks.</remarks>
public sealed record EditingAnnotation(Guid Id, int? SourceOrdinal, EditingAnnotationKind Kind,
    EditingRectangle? Bounds = null, string? Group = null, string? IndexLabel = null,
    EditingAnnotationStyle? Style = null, string? Text = null, bool CanEdit = false, bool IsRemoved = false)
{
    /// <summary>Признак одной из четырёх прежних команд создания, независимый от текущего разрешения.</summary>
    public bool IsAuthoringKind => Kind is EditingAnnotationKind.Marker or EditingAnnotationKind.Frame or
        EditingAnnotationKind.Text or EditingAnnotationKind.Note;
    /// <summary>Осторожный учёт удерживаемых строк для резервирования памяти текущего состояния и истории.</summary>
    internal int Characters => (Group?.Length ?? 0) + (IndexLabel?.Length ?? 0) + (Text?.Length ?? 0) + (Style?.Font?.Family.Length ?? 0);
    /// <summary>Отклоняет неверные исходные и черновые метаданные; исходная геометрия вне страницы остаётся представимой для Keep.</summary>
    public void Validate()
    {
        if (Id == Guid.Empty || SourceOrdinal is < 0 || !Enum.IsDefined(Kind) ||
            Bounds is { } bounds && !bounds.IsFinite ||
            Group?.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || Group?.Contains('\0') == true ||
            IndexLabel?.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || IndexLabel?.Contains('\0') == true ||
            Text?.Length > DocumentEditingState.MaximumAnnotationTextCharacters || Text?.Contains('\0') == true)
            throw new ArgumentException("Invalid annotation metadata.");
        Style?.Validate();
        if (CanEdit && (!IsAuthoringKind || Bounds is not { Width: > 0, Height: > 0 } || Style is null ||
            Kind is EditingAnnotationKind.Text or EditingAnnotationKind.Note && (Text is null || Style.Font is null)))
            throw new ArgumentException("Incomplete editable annotation.");
    }
}

/// <summary>Отложенная проверка источника выбранной страницы, не возможность отрисовки, сохранения и доступа.</summary>
/// <remarks>HasOpaqueContent protects unrepresented original blocks. Oversized/incomplete inspection must be
/// refused by the adapter, not reported as an empty successful page. Application owns native source resources.</remarks>
public sealed record EditingAnnotationInspection(ImmutableArray<EditingAnnotation> Marks, bool HasOpaqueContent = false);

/// <summary>Общее неизменное состояние аннотаций загруженной логической страницы без выбора и фильтра окна.</summary>
public sealed record EditingPageAnnotations(Guid Page, ImmutableArray<EditingAnnotation> Marks, bool HasOpaqueContent, bool IsModified = false);

/// <summary>Варианты видимости отдельного окна; их изменение не меняет намерение вывода и историю содержимого.</summary>
public enum EditingAnnotationViewMode
{
    /// <summary>Показывать все сохранённые слои.</summary>
    All,
    /// <summary>Скрывать все слои в этом представлении.</summary>
    Hidden,
    /// <summary>Показывать группу отображения текущего пользователя.</summary>
    CurrentGroup,
    /// <summary>Показывать только явно выбранные группы отображения.</summary>
    SelectedGroups
}

/// <summary>Чистое условие видимости для переносимого состояния редактора; сопоставление групп сохраняет прежние правила порядкового сравнения.</summary>
/// <remarks>It is intentionally absent from native output/removal requests. Group membership grants no write right.</remarks>
public sealed record EditingAnnotationView(EditingAnnotationViewMode Mode = EditingAnnotationViewMode.All,
    string? CurrentGroup = null, ImmutableHashSet<string>? Groups = null)
{
    /// <summary>Ограничивает отделённые метаданные представления при входе в Application/Core; подписи остаются содержимым и не дают полномочий.</summary>
    public void Validate()
    {
        if (!Enum.IsDefined(Mode) || CurrentGroup?.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || CurrentGroup?.Contains('\0') == true ||
            Groups?.Count > DocumentEditingState.MaximumAnnotationsPerPage)
            throw new ArgumentException("Invalid annotation view.");
        long characters = CurrentGroup?.Length ?? 0;
        if (Groups is not null)
            foreach (string group in Groups)
            {
                if (group is null || group.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || group.Contains('\0'))
                    throw new ArgumentException("Invalid annotation view group.");
                characters += group.Length;
            }
        if (characters > 8 * 1024 * 1024) throw new ArgumentException("Annotation view content exceeds budget.");
    }

    /// <summary>Определяет временную видимость без изменения отметки, выдачи полномочий и удаления содержимого.</summary>
    public bool Includes(EditingAnnotation mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        if (mark.IsRemoved) return false;
        return Mode switch
        {
            EditingAnnotationViewMode.All => true,
            EditingAnnotationViewMode.Hidden => false,
            EditingAnnotationViewMode.CurrentGroup => string.Equals(mark.Group, CurrentGroup, StringComparison.Ordinal),
            EditingAnnotationViewMode.SelectedGroups => mark.Group is { } group && ContainsOrdinal(group),
            _ => throw new ArgumentException("Invalid annotation view mode.")
        };
    }
    /// <summary>Напрямую использует нормализованные множества; внешний способ сравнения не расширяет прежнее порядковое сопоставление.</summary>
    private bool ContainsOrdinal(string group) => Groups is { } groups &&
        (groups.KeyComparer.Equals(StringComparer.Ordinal) ? groups.Contains(group) : groups.Any(value => string.Equals(value, group, StringComparison.Ordinal)));
}
