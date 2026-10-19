using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Типизированный результат планирования; ошибка не представляется успешным пустым планом.</summary>
public enum OutputPlanStatus
{
    /// <summary>План метаданных построен; выдача всё ещё перепроверяет источник и права.</summary>
    Valid,
    /// <summary>Неверный, противоречивый, повторный, пустой или чрезмерный черновик.</summary>
    InvalidSelection,
    /// <summary>Источник, имя, сведения или выбор со смешанными правами требуют явной проверки.</summary>
    ReviewRequired,
    /// <summary>Выбранный способ передачи запрещён для всего выбранного набора.</summary>
    RightsDenied,
    /// <summary>Точная возможность запроса недоступна или выходит за проверенные правила данного компонента.</summary>
    UnsupportedCapability
}

/// <summary>Безопасные подробности отказа, независимые от строк документа, исключений ОС и сообщений поставщика.</summary>
public enum OutputPlanIssue
{
    /// <summary>Успех; диагностики отказа нет.</summary>
    None,
    /// <summary>Отсутствующие, неинициализированные, неизвестные значения либо противоречивый ввод.</summary>
    InvalidShape,
    /// <summary>Превышено ограниченное резервирование метаданных; скрытое усечение не выполняется.</summary>
    CapacityExceeded,
    /// <summary>Не выбран файл либо в многостраничном элементе нет допустимой страницы.</summary>
    EmptyOutput,
    /// <summary>Повторное место, исходное изображение, артефакт, страница или идентификатор аннотации.</summary>
    DuplicateIdentity,
    /// <summary>Неизвестная, исключённая, выходящая за пределы страница либо несогласованный граф.</summary>
    InvalidPage,
    /// <summary>Пустой, неконечный, выходящий за страницу или многостраничный фрагмент.</summary>
    InvalidFragment,
    /// <summary>Источник изменился, недоступен или больше не совпадает с зафиксированными данными.</summary>
    SourceChanged,
    /// <summary>Текущие наблюдения отсутствуют, не совпадают, недоступны или превысили срок.</summary>
    FactsUnavailable,
    /// <summary>Логическое имя файла закодировало бы путь, пустой компонент или компонент из точки.</summary>
    UnsafeLogicalName,
    /// <summary>Для Download нет причины хотя бы из двух значащих символов.</summary>
    ReasonRequired,
    /// <summary>Один или несколько выбранных элементов не имеют разрешения выбранного способа передачи.</summary>
    TransportDenied,
    /// <summary>Разрешённые и запрещённые элементы требуют явного выбора подмножества; скрыто ничего не исключалось.</summary>
    MixedRights,
    /// <summary>Адаптер не обрабатывает точный зафиксированный запрос.</summary>
    TransportUnsupported,
    /// <summary>Прямая команда фрагмента Email/Download ещё не подтверждена исходной реализацией.</summary>
    DirectFragmentUnsupported,
    /// <summary>Права Print проверены, но фильтр групп, копии и компоновка требуют отдельного контракта печати.</summary>
    PrintContractRequired
}

/// <summary>Проверенные метаданные вывода одного выбранного изображения или файла с сохранением имён и порядка страниц.</summary>
/// <remarks>Source resources/leases remain owned by Application. Original files have no format/pages;
/// paged items retain selected immutable page/annotation metadata. No renderer or release receipt is held.</remarks>
public sealed class OutputPlanItem
{
    internal OutputPlanItem(OutputSelectionItem selection, OutputItemFacts reviewedFacts, string basename,
        string extension, ImmutableArray<EditingPage> pages, ImmutableDictionary<Guid, EditingPageAnnotations> annotations)
    {
        ReviewedFacts = reviewedFacts; Name = selection.Name; LogicalBaseName = basename;
        Extension = extension; ContentKind = selection.ContentKind; Format = selection.Editing?.Format;
        PageChoice = selection.PageChoice; Fragment = selection.Fragment; Pages = pages; Annotations = annotations;
        Artifacts = selection.Artifacts;
    }

    /// <summary>Точное наблюдение проверки, включая источник, версию и независимые права.</summary>
    public OutputItemFacts ReviewedFacts { get; }
    /// <summary>Неизменные исходные данные имени; эти строки содержимого нельзя журналировать.</summary>
    public OutputNameSelection Name { get; }
    /// <summary>Логическое имя без пути; допустимость в ОС и совпадения имён проверяет адаптер назначения.</summary>
    public string LogicalBaseName { get; }
    /// <summary>Выбранное написание перечисления или точное исходное расширение без начальной точки.</summary>
    public string Extension { get; }
    /// <summary>Прежнее объединение строк, включая расширение, уже присутствующее в исходном имени.</summary>
    public string LogicalFileName => $"{LogicalBaseName}.{Extension}";
    /// <summary>Исходный локальный файл либо намерение постраничного кодирования.</summary>
    public OutputContentKind ContentKind { get; }
    /// <summary>Явный выбор PDF/TIFF для постраничного вывода; null означает исходный файл.</summary>
    public EditingOutputFormat? Format { get; }
    /// <summary>Зафиксированное намерение выбора страниц, сохраняемое даже при совпадении страниц All и Selected.</summary>
    public OutputPageChoice PageChoice { get; }
    /// <summary>Явный фрагмент печати, отдельный от существующей сохраняемой обрезки каждой страницы.</summary>
    public OutputFragment? Fragment { get; }
    /// <summary>Точные включённые страницы в текущем порядке правок с сохранением исходных индексов и всех параметров вывода.</summary>
    public ImmutableArray<EditingPage> Pages { get; }
    /// <summary>Зафиксированные загруженные метаданные слоёв выбранных страниц; отсутствующие строки сохраняют отложенное владение источником.</summary>
    public ImmutableDictionary<Guid, EditingPageAnnotations> Annotations { get; }
    /// <summary>Зафиксированные ограниченные проверки артефактов для проверки исходных индексов страниц; заимствованиями артефактов не владеет.</summary>
    public ImmutableArray<OutputArtifactFacts> Artifacts { get; }
}

/// <summary>Проверенный точный состав будущей подготовки; создаётся только OutputPlanBuilder.</summary>
/// <remarks>Immutable and free of output effects. A valid plan is not an authorization receipt:
/// the future release owner must recheck source visibility, rights, options and resource leases.</remarks>
public sealed class OutputPlan
{
    internal OutputPlan(OutputTransport transport, string rawReason, ImmutableArray<OutputPlanItem> items)
    { Transport = transport; RawReason = rawReason; Items = items; }

    /// <summary>Операция, для которой проверены права; не разрешение другого способа передачи.</summary>
    public OutputTransport Transport { get; }
    /// <summary>Точно зафиксированная причина; последующее преобразование для аудита является отдельным действием.</summary>
    public string RawReason { get; }
    /// <summary>Точный выбранный состав в зафиксированном порядке вложений.</summary>
    public ImmutableArray<OutputPlanItem> Items { get; }
}

/// <summary>Взаимоисключающие план и типизированный отказ; конструкторы исключают успех с null и пустым планом.</summary>
public sealed class OutputPlanResult
{
    private OutputPlanResult(OutputPlanStatus status, OutputPlanIssue issue, Guid? itemId, OutputPlan? plan)
    { Status = status; Issue = issue; ItemId = itemId; Plan = plan; }

    /// <summary>Категория для решения: исправить ввод, проверить сведения или сообщить отказ либо отсутствие возможности.</summary>
    public OutputPlanStatus Status { get; }
    /// <summary>Безопасная машиночитаемая подробность без исходного содержимого.</summary>
    public OutputPlanIssue Issue { get; }
    /// <summary>Необязательное постоянное место выбора, требующее внимания, а не имя файла.</summary>
    public Guid? ItemId { get; }
    /// <summary>Присутствует только для Valid; вызывающая сторона всё ещё отвечает за проверки выдачи и срок ресурсов.</summary>
    public OutputPlan? Plan { get; }

    internal static OutputPlanResult Success(OutputPlan plan) => new(OutputPlanStatus.Valid, OutputPlanIssue.None, null, plan);

    /// <summary>Создаёт типизированную ошибку без выдуманных метаданных плана; также используется классификацией чтения сведений слоя приложения.</summary>
    public static OutputPlanResult Refuse(OutputPlanStatus status, OutputPlanIssue issue, Guid? itemId = null)
    {
        if (!Enum.IsDefined(status) || status == OutputPlanStatus.Valid || !Enum.IsDefined(issue) ||
            issue == OutputPlanIssue.None || itemId == Guid.Empty)
            throw new ArgumentException("Invalid output refusal.");
        return new(status, issue, itemId, null);
    }
}
