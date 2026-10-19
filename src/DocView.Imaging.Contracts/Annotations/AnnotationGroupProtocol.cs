namespace DocView.Imaging.Contracts;

/// <summary>Закрытое чтение только метаданных авторов неизменного артефакта с подстановкой загруженных групп черновика в слое приложения.</summary>
/// <remarks>Indices are unique ascending native indices, including recoverable deleted pages. No UI authority,
/// pixels or document text crosses this protocol. The provider owns the source and process deadline.</remarks>
public sealed record AnnotationGroupRequest(string FilePath, long ExpectedBytes, string Format, int ExpectedPages,
    int[] Pages, int? SourceCodePage, int[]? ValidationOnlyPages = null, int Version = 1);

/// <summary>Полная последовательность Start/Group/Ready либо постоянная конечная ошибка; подписи групп не журналируются.</summary>
public sealed record AnnotationGroupReply(string Kind, int Count, int Position, string? Group = null, string? Error = null, int Version = 1);

/// <summary>Общие ограничения метаданных всего документа без изображений всего документа и неограниченных строковых пакетов.</summary>
public static class AnnotationGroupProtocol
{
    /// <summary>Не более 100000 исходных индексов и их подмножества только для проверки плюс один ограниченный доверенный путь источника.</summary>
    public const int MaximumRequestBytes = 2 * 1024 * 1024;
    /// <summary>Один пакет экранированной подписи, независимый от размера документа и страницы.</summary>
    public const int MaximumReplyBytes = 32 * 1024;
    /// <summary>Тот же предел уникальных подписей, что у переносимого фильтра видимости.</summary>
    public const int MaximumGroups = 4096;
    /// <summary>Общий учёт символов различных подписей, включая объединение разных артефактов.</summary>
    public const int MaximumCharacters = 8 * 1024 * 1024;
    /// <summary>Проверяет доверенные сведения и возрастающие индексы до открытия ресурсов источника.</summary>
    public static void Validate(AnnotationGroupRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Version != 1 || string.IsNullOrWhiteSpace(request.FilePath) || request.FilePath.Length > 2048 ||
            !Path.IsPathFullyQualified(request.FilePath) || request.ExpectedBytes is <= 0 or > SourcePreparationProtocol.MaximumSourceBytes ||
            !NativeSourceFormat.IsSupported(request.Format) || request.ExpectedPages is < 1 or > SourcePreparationProtocol.MaximumPages ||
            request.Format == "TIF" && request.ExpectedPages > short.MaxValue + 1 ||
            NativeSourceFormat.IsRaster(request.Format) && request.ExpectedPages != 1 || request.SourceCodePage is <= 0 ||
            request.Pages is null || request.Pages.Length is < 1 or > SourcePreparationProtocol.MaximumPages)
            throw new ArgumentException("Invalid annotation group request.");
        int previous = -1;
        foreach (int index in request.Pages)
        {
            if (index <= previous || index >= request.ExpectedPages) throw new ArgumentException("Invalid annotation group indices.");
            previous = index;
        }
        if (request.ValidationOnlyPages is { } validation)
        {
            if (validation.Length > request.Pages.Length) throw new ArgumentException("Invalid annotation validation indices.");
            previous = -1;
            foreach (int index in validation)
            {
                if (index <= previous || Array.BinarySearch(request.Pages, index) < 0) throw new ArgumentException("Invalid annotation validation indices.");
                previous = index;
            }
        }
    }
    /// <summary>Проверяет содержимое без нормализации; null и пустая строка не являются выбираемыми исходными группами.</summary>
    public static void ValidateGroup(string group)
    {
        if (string.IsNullOrEmpty(group) || group.Length > AnnotationInspectionProtocol.MaximumLabelCharacters || group.Contains('\0'))
            throw new InvalidDataException("Invalid annotation group label.");
    }
}
