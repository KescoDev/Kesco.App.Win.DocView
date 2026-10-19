namespace DocView.Imaging.Contracts;

/// <summary>Ограниченная числовая структура без текста документа, закрытых байтов тегов и буферов пикселей.</summary>
public sealed record TiffStructureDiagnostic(long FileBytes, string ByteOrder, int Magic, bool BigTiff,
    long? FirstIfd, int PageIndex, long? SelectedIfd, long? EntryCount, TiffTagDiagnostic[] Tags,
    int CapturedEntries, long OmittedEntries, bool Truncated, string Status);
/// <summary>Только разрешённые технические числовые поля; смещения и количества не раскрывают содержимое.</summary>
public sealed record TiffTagDiagnostic(int Id, int Type, long Count, long ValueOrOffset, long[] Values);
/// <summary>Границы разбора при отказе, отдельные от версии и заголовка оболочки.</summary>
public sealed record WangBoundsDiagnostic(int Offset, int Remaining, int? Kind, int? DescriptorBytes,
    int? DataBytes, int ParsedRecords, string Rule);
