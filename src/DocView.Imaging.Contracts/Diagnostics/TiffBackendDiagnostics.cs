namespace DocView.Imaging.Contracts;

/// <summary>Идентификатор скомпилированного кодека из фактически выбранной реализации, а не метка окружения.</summary>
public sealed record TiffBackendIdentity(string Backend, string LibraryVersion, int? NativeAbi, bool BigTiff,
    string[] AvailableCodecs);

/// <summary>Монотонные измерения стадий; сумма времени вызовов отличается от включительных интервалов фактического времени.</summary>
public sealed record TiffStageMeasurement(string Stage, long StartTick, long DurationTicks, int Calls, string Aggregation);

/// <summary>Необязательная диагностика версии 1 в существующих JSON-заголовках с префиксом длины, без байтов документа и путей.</summary>
public sealed record TiffRequestDiagnostics(int Version, string OperationId, long Frequency,
    TiffBackendIdentity Identity, TiffStageMeasurement[] Stages, string[] Missing, bool NestedDurationsAdditive = false)
{
    /// <summary>Явно включаемые ограниченные интервалы прямых API выбранного TIFF; null означает, что сбор не включался.</summary>
    public TiffLibraryCapture? LibraryCalls { get; init; }
    /// <summary>Фактическая ограниченная структура, полученная из дескриптора чтения во владении запроса.</summary>
    public TiffStructureDiagnostic? Structure { get; init; }
}

/// <summary>Один фактический интервал вызова API или оболочки, включая обработчики ввода-вывода библиотеки; не чистое процессорное время.</summary>
public sealed record TiffLibraryInterval(string Library, long StartTick, long DurationTicks, string Outcome);

/// <summary>Complete описывает только границу выбранного TIFF, а не PDF, Core и полное действие интерфейса.</summary>
public sealed record TiffLibraryCapture(string Clock, TiffLibraryInterval[] Intervals, int Calls, int DroppedEvents,
    bool Complete, string Scope);
