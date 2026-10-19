namespace DocView.Imaging.Contracts;

/// <summary>Ограниченные технические сведения отказа без пути источника, текста аннотаций, имени шрифта и сообщения кодека.</summary>
public sealed record PageFailureDiagnostic(string Stage, string Reason, string? Feature = null,
    long? Expected = null, long? Actual = null, int? MarkOrdinal = null, uint? MarkKind = null,
    int? CodePage = null, int? Orientation = null, int? BitsPerSample = null, uint? Compression = null,
    string? ExpectedFormat = null, string? ActualFormat = null)
{
    /// <summary>Закрытый переносчик исключения стадий чтения и отрисовки до пересечения границы рабочего процесса.</summary>
    public const string ExceptionDataKey = "DocView.Page.ReadFailure";
    /// <summary>Метка скомпилированного механизма, сохраняемая даже при невозможности загрузить его DLL.</summary>
    public string? Backend { get; init; }
    /// <summary>Числовой идентификатор ошибки, включая нарушение совместного доступа Windows, без небезопасного сообщения ОС.</summary>
    public int? HResult { get; init; }
    /// <summary>Точный проверенный инвариант пакета, а не содержимое аннотаций.</summary>
    public WangBoundsDiagnostic? WangBounds { get; init; }
    /// <summary>Явное происхождение профиля; Unknown означает отсутствие вывода о кодировке.</summary>
    public string? CodePageSource { get; init; }
    /// <summary>Ограниченная длина закодированного поля без его текста.</summary>
    public int? EncodedFieldBytes { get; init; }
    /// <summary>Замкнутый структурный идентификатор поля: FontFace, OiGroup, OiIndex или OiAnText.</summary>
    public string? EncodingField { get; init; }
    /// <summary>Идентичность пакетов Wang, отдельная от нарушенного инварианта длины.</summary>
    public uint? WangHeader { get; init; }
    /// <summary>Фактический признак разрядности целого числа.</summary>
    public uint? WangIntegerWidth { get; init; }
    /// <summary>Известный вид объекта файловой системы при ошибке открытия; Unknown означает также ошибку доступа к метаданным.</summary>
    public string? SourceObjectKind { get; init; }
    /// <summary>Проверяет даже диагностику до записи ответа закрытого рабочего процесса в журнал.</summary>
    public void Validate()
    {
        if (!Code(Stage) || !Code(Reason) || Feature is not null && !Code(Feature) ||
            ExpectedFormat is not null && !NativeSourceFormat.IsSupported(ExpectedFormat) ||
            ActualFormat is not null && ActualFormat != "Unknown" && !NativeSourceFormat.IsSupported(ActualFormat) ||
            MarkOrdinal is < 0 || CodePage is < 0 || BitsPerSample is < 0 ||
            Backend is not (null or "Managed" or "Native" or "Unknown"))
            throw new InvalidDataException("Invalid page failure diagnostic.");
        if (CodePageSource is not (null or "ExplicitArchiveProfile" or "Unknown") || EncodedFieldBytes is < 0 or > 64000 ||
            EncodingField is not (null or "FontFace" or "OiGroup" or "OiIndex" or "OiAnText"))
            throw new InvalidDataException("Invalid encoding diagnostic.");
        if (SourceObjectKind is not (null or "File" or "Directory" or "Missing" or "Unknown")) throw new InvalidDataException("Invalid source kind.");
    }
    private static bool Code(string? value) => value is { Length: > 0 and <= 96 } &&
        value.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_');
}
