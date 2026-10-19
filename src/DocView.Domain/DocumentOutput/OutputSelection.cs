using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Выбранная операция выдачи; ни одно из этих прав не подразумевает остальные.</summary>
public enum OutputTransport
{
    /// <summary>Сохранить готовый файл в выбранное пользователем назначение.</summary>
    Download,
    /// <summary>Приложить результат к отдельно разрешённому почтовому запросу.</summary>
    Email,
    /// <summary>Подготовить содержимое для отдельно настроенной операции печати.</summary>
    Print
}

/// <summary>Наблюдаемое разрешение или поддержка адаптера, оцениваемые отдельно для каждого способа передачи.</summary>
/// <remarks>These facts are supplied by Application; their presence is not a release receipt.</remarks>
public readonly record struct OutputRights(bool Download, bool Email, bool Print)
{
    /// <summary>Оценивает только запрошенную операцию без объединения посторонних разрешений.</summary>
    public bool Allows(OutputTransport transport) => transport switch
    {
        OutputTransport.Download => Download,
        OutputTransport.Email => Email,
        OutputTransport.Print => Print,
        _ => false
    };
}

/// <summary>Происхождение, используемое владельцем локальной регистрации для получения соответствующих прав.</summary>
public enum OutputLocalProvenance
{
    /// <summary>Файл, явно добавленный в выбор, включая почтовые вложения.</summary>
    FreeFile,
    /// <summary>Источник папки дисковых изображений; прежняя реализация даёт этому маршруту все файловые права.</summary>
    ImageFolder,
    /// <summary>Источник сканера, требующий прав несохранённого документа.</summary>
    ScanFolder,
    /// <summary>Источник факса, требующий прав несохранённого документа.</summary>
    FaxFolder
}

/// <summary>Идентификатор источника без пути; планирование принимает только два закрытых для наследования варианта ниже.</summary>
public abstract record OutputSource;

/// <summary>Реальные архивные идентификаторы документа и изображения; время создания и индекс изображения не являются токеном версии.</summary>
public sealed record ArchiveOutputSource(int DocumentId, int ImageId) : OutputSource;

/// <summary>Идентификатор клиентской регистрации без искусственных архивных идентификаторов; заимствованием артефакта владеет слой приложения.</summary>
public sealed record LocalOutputSource(Guid RegistrationId, OutputLocalProvenance Provenance) : OutputSource;

/// <summary>Одно наблюдение владельца источника для фиксации и последующей проверки плана.</summary>
/// <param name="ItemId">Stable selection-slot identity, independent of UI index and logical filename.</param>
/// <param name="Source">Exact archive or registered local source, never a path.</param>
/// <param name="ContentVersion">Client-owned invalidation marker for the inspected source. Not a DB rowversion.</param>
/// <param name="EditingRevision">Captured editor version; zero is also used for an unchanged original-file request.</param>
/// <param name="Available">The owner still has a usable, visible source; this does not grant a transport right.</param>
/// <param name="Rights">Current independent authorization facts.</param>
/// <param name="SupportedTransports">Adapter support for this request's exact options, separate from authorization.</param>
public sealed record OutputItemFacts(Guid ItemId, OutputSource Source, Guid ContentVersion, long EditingRevision,
    bool Available, OutputRights Rights, OutputRights SupportedTransports);

/// <summary>Отличает намерение постраничного PDF/TIFF от копирования зарегистрированного локального файла без выдуманного графа страниц.</summary>
public enum OutputContentKind
{
    /// <summary>Существующие метаданные страниц редактора и выбранный формат PDF/TIFF.</summary>
    Paged,
    /// <summary>Точный исходный локальный файл без преобразования страниц и намерения наложений.</summary>
    OriginalFile
}

/// <summary>Правила принадлежности страниц; All и Selected сохраняют текущий порядок редактора.</summary>
public enum OutputPageChoice
{
    /// <summary>Все включённые страницы зафиксированного графа.</summary>
    All,
    /// <summary>Явный набор идентификаторов включённых страниц графа в порядке графа.</summary>
    Selected,
    /// <summary>Один явный фрагмент печати в исходных координатах.</summary>
    Fragment
}

/// <summary>Один ограниченный исходный фрагмент; владелец представления преобразует видимую область и поворот до фиксации.</summary>
public sealed record OutputFragment(Guid PageId, EditingRectangle Rectangle);

/// <summary>Проверенное число исходных страниц для отклонения выходящих за пределы ссылок артефакта без открытия файла.</summary>
public sealed record OutputArtifactFacts(Guid ArtifactId, int PageCount);

/// <summary>Исходные пользовательские строки и подтверждённые исходником данные имени, а не правила имён файлов ОС.</summary>
/// <param name="RawDisplayName">Exact source document display name, retained even when unsuitable as a filename.</param>
/// <param name="RawRequestedName">Exact custom input, including spaces/extensions; null/empty falls back to automatic.</param>
/// <param name="UseAutomaticName">Explicit automatic-name choice.</param>
/// <param name="AutomaticBaseName">Platform-projected automatic basename, before the nonmain image suffix.</param>
/// <param name="IsMainImage">Main images have no suffix even with a positive index.</param>
/// <param name="ImageIndex">Original nonmain image index; unrelated to the captured item order.</param>
/// <param name="OriginalExtension">Exact original extension without its leading dot, for original-file output.</param>
public sealed record OutputNameSelection(string RawDisplayName, string? RawRequestedName, bool UseAutomaticName,
    string AutomaticBaseName, bool IsMainImage, int ImageIndex, string OriginalExtension);

/// <summary>Отделённый неизменный черновик изображения или файла; неотмеченные элементы сохраняются явно, а не исключаются фильтром прав.</summary>
/// <remarks>Paged requests borrow existing immutable editor metadata, not its mutable owner or native resources.
/// Original-file requests have no graph/artifact declarations/selected IDs/fragment. All arrays must be initialized.</remarks>
public sealed record OutputSelectionItem(OutputItemFacts CapturedFacts, bool IsSelected, OutputNameSelection Name,
    OutputContentKind ContentKind, DocumentEditingSnapshot? Editing, ImmutableArray<OutputArtifactFacts> Artifacts,
    OutputPageChoice PageChoice, ImmutableArray<Guid> SelectedPageIds, OutputFragment? Fragment = null);

/// <summary>Одна неизменная фиксация интерфейса в фактическом порядке вложений; последующие правки должны создавать новое значение.</summary>
/// <remarks>Reason is raw input. Download requires a nontrivial trimmed reason, but planning never rewrites it.
/// Empty document output is refused; body-only email belongs to the separate mail workflow.</remarks>
public sealed record OutputSelection(OutputTransport Transport, string RawReason, ImmutableArray<OutputSelectionItem> Items);
