using DocView.Domain;

namespace DocView.Application;

/// <summary>Идентификаторы стиля источника для локальных настроек отображения; не контексты полномочий.</summary>
public enum DocumentListStyle
{
    /// <summary>Собственный или замещаемый список Work.</summary>
    Work,
    /// <summary>Общий список Work с собственным исходным стилем.</summary>
    SharedWork,
    /// <summary>Стиль Work с полным доступом.</summary>
    FullAccessWork,
    /// <summary>Сохранённая принадлежность Found.</summary>
    Found,
    /// <summary>Результаты прямого выполнения сохранённого запроса.</summary>
    SavedQuery,
    /// <summary>Сгруппированный архивный каталог.</summary>
    Catalog,
    /// <summary>Ссылки закреплённых или независимо открытых документов.</summary>
    Document,
    /// <summary>Список входящих факсов.</summary>
    IncomingFax,
    /// <summary>Список исходящих факсов.</summary>
    OutgoingFax,
    /// <summary>Изображения локального диска.</summary>
    DiskImages,
    /// <summary>Почтовая рабочая область.</summary>
    Mail
}

/// <summary>Переносимые сохранённые идентичность, ширина, позиция и видимость столбца без объектов WPF.</summary>
public sealed record DocumentColumnPreference(DocumentSortField Field, int Position, double Width, bool Visible);

/// <summary>Профиль списка по исходному стилю, общий для папок одного стиля.</summary>
public sealed record DocumentListProfile(DocumentListStyle Style, DocumentSort Sort, IReadOnlyList<DocumentColumnPreference> Columns);

/// <summary>Исходное размещение InfoGrid и явно изменённые вручную размеры; основное окно по умолчанию остаётся развёрнутым.</summary>
public sealed record WorkspaceLayoutPreference(int MessagePlacement = 0, bool MessagesVisible = true,
    double LeftFraction = .25, double TreeHeight = 183, double ListMessageHeight = 48,
    double SideMessageWidth = 160, double BottomMessageHeight = 120, WorkspaceWindowPlacement? Window = null,
    int SubWindowMessagePlacement = 0, bool ShowPagesPanel = true)
{
    /// <summary>Исходное пассивное чтение сообщения предшествует загрузке изображения; запись и отметка прочтения не подразумеваются.</summary>
    public bool LoadMessagesFirst { get; init; }
    /// <summary>Электронный вариант по умолчанию для следующего документа, без автоматического повторного открытия контекста.</summary>
    public bool ShowWebPanel { get; init; }
    /// <summary>Локальная панель команд аннотаций TIFF, независимая от видимости отрисованных аннотаций.</summary>
    public bool ShowNoteBar { get; init; }
    /// <summary>Исходное значение General.PersonMessage по умолчанию для выбора получателей сообщения.</summary>
    public bool PersonMessage { get; init; } = true;
    /// <summary>Исходный явный выбор General.CatchScan для штрихкодов и запуска; не автоматическая активация физического сканера.</summary>
    public bool CatchBarcode { get; init; }
    /// <summary>Исходный порог уточнения обратного вызова General.MaxSearchResults; разбиение на страницы ограничивается отдельно.</summary>
    public int MaximumSearchResults { get; init; } = 500;
}

/// <summary>Логические границы восстановления основного окна; геометрия не разрешает повторное открытие документа и контекста.</summary>
public sealed record WorkspaceWindowPlacement(double Left, double Top, double Width, double Height, bool Maximized);

/// <summary>Неизменный снимок локальных настроек, отдельный от существующих транзакционных настроек каталога в БД.</summary>
public sealed record WorkspaceDisplayPreferences(WorkspaceLayoutPreference Layout, IReadOnlyList<DocumentListProfile> Profiles,
    DocumentLinkDisplayPreference? Links = null)
{
    /// <summary>Одна успешная видимая область основного окна; не содержит пути и контекста полномочий и не открывает документ.</summary>
    public LastImageViewport? LastViewport { get; init; }
    /// <summary>Единый профиль основного списка документов. Исторические профили доступны для переноса и служебных представлений.</summary>
    public DocumentListProfile? UnifiedProfile { get; init; }
    /// <summary>Сохраняет исходный открытый конструктор с двумя аргументами для существующих вызовов.</summary>
    public WorkspaceDisplayPreferences(WorkspaceLayoutPreference Layout, IReadOnlyList<DocumentListProfile> Profiles)
        : this(Layout, Profiles, null) { }
    /// <summary>Сохраняет исходное позиционное разложение на два значения.</summary>
    public void Deconstruct(out WorkspaceLayoutPreference layout, out IReadOnlyList<DocumentListProfile> profiles)
    { layout = Layout; profiles = Profiles; }
    /// <summary>Чистые значения по исходным правилам для первого запуска и изолированных демонстрационных сценариев.</summary>
    public static WorkspaceDisplayPreferences Default { get; } = new(new(), []);

    /// <summary>Возвращает исходные столбцы по умолчанию без предварительного создания визуальных контейнеров.</summary>
    public static DocumentListProfile DefaultProfile(DocumentListStyle style) => new(style, DocumentSort.Default,
        Array.AsReadOnly(new[]
        {
            new DocumentColumnPreference(DocumentSortField.IsRead,0,65,true),new(DocumentSortField.Title,1,210,true),
            new(DocumentSortField.TypeName,2,110,true),new(DocumentSortField.Number,3,90,true),new(DocumentSortField.DocumentDate,4,95,true),
            new(DocumentSortField.MessageAt,5,135,true),new(DocumentSortField.AccountingMarks,6,70,true),
            new(DocumentSortField.Description,7,220,true),new(DocumentSortField.DocumentId,8,80,true)
        }));

    /// <summary>Отклоняет повреждённые локальные данные и превышение ограничений до передачи компоновке и сортировке поставщика.</summary>
    public void Validate()
    {
        LastViewport?.Validate();
        Links?.Validate();
        if(Layout is null || !double.IsFinite(Layout.LeftFraction) || Layout.LeftFraction is < .1 or > .75 ||
            Layout.MessagePlacement is < 0 or > 2 || Layout.SubWindowMessagePlacement is < 0 or > 2 || Layout.MaximumSearchResults<1 || !Valid(Layout.TreeHeight,40,2000) ||
            !Valid(Layout.ListMessageHeight,24,2000) || !Valid(Layout.SideMessageWidth,80,3000) || !Valid(Layout.BottomMessageHeight,40,2000) ||
            Layout.Window is { } window && (!Valid(window.Left,-100000,100000) || !Valid(window.Top,-100000,100000) ||
                !Valid(window.Width,720,16000) || !Valid(window.Height,430,16000)) ||
            Profiles is null || Profiles.Count > Enum.GetValues<DocumentListStyle>().Length ||
            Profiles.Any(x=>x is null || !Enum.IsDefined(x.Style)) || Profiles.Select(x=>x.Style).Distinct().Count()!=Profiles.Count)
            throw new InvalidDataException("Invalid workspace display preferences.");
        foreach(var profile in UnifiedProfile is { } unified ? Profiles.Append(unified) : Profiles)
        {
            if(!Enum.IsDefined(profile.Style) || profile.Sort is null || profile.Columns is null || profile.Columns.Count!=9 ||
                profile.Columns.Any(x=>x is null || !Enum.IsDefined(x.Field) || x.Position is < 0 or > 8 || !Valid(x.Width,35,2000)) ||
                profile.Columns.Select(x=>x.Field).Distinct().Count()!=9 || profile.Columns.Select(x=>x.Position).Distinct().Count()!=9 ||
                !profile.Columns.Any(x=>x.Visible)) throw new InvalidDataException("Invalid document column profile.");
        }
    }
    private static bool Valid(double value,double min,double max)=>double.IsFinite(value)&&value>=min&&value<=max;
}

/// <summary>Интерфейс локального хранения отображения одной рабочей области; не содержит контрактов БД, ОС и представления.</summary>
/// <remarks>Callers own/await operations and serialize writes. Implementations apply finite I/O deadlines,
/// atomic replacement and bounded reading. Missing file returns Default; invalid data is an explicit failure.</remarks>
public interface IWorkspaceDisplayStore
{
    /// <summary>Читает снимок профиля пользователя ОС и источника, не меняя настройки каталога в БД.</summary>
    Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token);
    /// <summary>Атомарно сохраняет проверенный неизменный снимок; отмена до замены сохраняет старый файл.</summary>
    Task WriteAsync(WorkspaceDisplayPreferences preferences, CancellationToken token);
}
