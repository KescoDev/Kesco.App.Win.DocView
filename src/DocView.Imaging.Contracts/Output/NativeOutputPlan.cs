using System.Collections.Immutable;

namespace DocView.Imaging.Contracts;

/// <summary>Закрытые неизменные сведения источника формата; путь и хеш не попадают в представление и рабочие журналы.</summary>
/// <remarks>The enclosing provider lends a sealed artifact. This descriptor grants no access/save permission;
/// native preparation additionally rechecks bytes/hash/page count while holding a read guard.</remarks>
public sealed record NativeOutputSource(string FilePath, long ExpectedBytes, int ExpectedPages, string Sha256);

/// <summary>Явные правила вывода слоёв, отдельные от выбора просмотрщика и видимости групп.</summary>
public enum NativeAnnotationOutput
{
    /// <summary>Сохранить удерживаемые исходные слои; изменённое оформление требует собственного поддерживаемого адаптера.</summary>
    Keep,
    /// <summary>Явное намерение включить слои в растр; не поддерживается до реализации полного контракта оформления.</summary>
    Burn,
    /// <summary>Явное удаление всех исходных слоёв с текущими полномочиями, а не запасной путь отрисовки.</summary>
    Remove
}

/// <summary>Одна включённая выходная страница PDF/TIFF со ссылкой на зафиксированный закрытый источник, без пикселей и владения системными ресурсами.</summary>
/// <remarks>Source selects the plan descriptor; Page retains original native geometry/index. Removed ordinals
/// must be explicit original identities. HasModifiedLayers prevents returning an unedited source as an edited
/// output; supported TIFF Wang patches/new records are separate bounded edit metadata with an explicit
/// codepage. PDF appearance/Burn and native Wang geometry changes remain separate capabilities. Output has
/// no view filter and explicit Remove carries no authoring edits.</remarks>
public sealed record NativeOutputPage(int Source, NativeEditingPage Page, PageRenderRegion Crop, int QuarterTurns,
    NativeAnnotationOutput Annotations = NativeAnnotationOutput.Keep, ImmutableArray<int> RemovedOrdinals = default,
    bool HasModifiedLayers = false, NativePixelColor Color = NativePixelColor.Preserve, ImmutableArray<NativeAnnotationEdit> Edits = default);

/// <summary>Подготовка включённых страниц только рабочим процессом в исключительный закрытый выходной путь, зарезервированный вызывающей стороной.</summary>
/// <remarks>Provider owns the parent deadline/job, source leases and every registered partial output. This
/// immutable plan is not an IPC frame by itself or an Application save request. Native content preservation
/// is separate from DB-stamp preparation, authority and B13 server publication.</remarks>
public sealed record NativeOutputPlan(ImmutableArray<NativeOutputSource> Sources, ImmutableArray<NativeOutputPage> Pages,
    string OutputPath, long MaximumBytes = SourcePreparationProtocol.MaximumSourceBytes, string Format = "PDF",
    int? SourceCodePage = null, int? FirstSaveUnixSeconds = null)
{
    /// <summary>Необязательная фактическая отметка аудита, записываемая и читаемая обратно до готовой квитанции; полномочий не даёт.</summary>
    public NativeArchiveReleaseMark? ReleaseMark { get; init; }
}

/// <summary>Подтверждение физической закрытой подготовки после открытия заново закрытого потока, а не квитанция сервера и хранения.</summary>
/// <remarks>The caller owns the prepared file and must retain cleanup ownership. Structural checks do not
/// establish every text/AP/resource fidelity property; stage tests and later accepted inspection do that.</remarks>
public sealed record PreparedNativeOutput(long Bytes, string Sha256, int PageCount, bool OriginalPassthrough,
    ImmutableArray<NativeEditingPage> Pages);
