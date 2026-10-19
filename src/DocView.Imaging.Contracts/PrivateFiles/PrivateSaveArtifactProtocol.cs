namespace DocView.Imaging.Contracts;

/// <summary>Закрытое неизменное подтверждение артефакта без свойств документа, пользовательских путей и повторно исполнимых запросов.</summary>
public sealed record PrivateSaveArtifactDescriptor(Guid ArtifactId, string Format, int Pages, long Bytes, string Sha256);

/// <summary>Одна управляемая команда копирования, чтения и удаления; только доверенная инфраструктура определяет временную исходную рабочую область.</summary>
/// <remarks>Copy never mutates or deletes source. Root/Workspace/fingerprint are private stdio data, never CLI/log fields.
/// This is filesystem durability, not a SQL/native save receipt or authority to reset a document's dirty state.</remarks>
public sealed record PrivateSaveArtifactRequest(string Root, string Action, Guid OperationId,
    PrivateSaveArtifactDescriptor? Artifact = null, string? SourceWorkspace = null, int Version = 1);

/// <summary>Подтверждение из замкнутого набора после физической проверки; ошибки не раскрывают пути, содержимое и сообщения исключений.</summary>
public sealed record PrivateSaveArtifactReply(Guid OperationId, Guid ArtifactId, bool Sealed = false,
    bool Removed = false, string? Error = null, int Version = 1);

/// <summary>Пределы области, идентификаторов и байтов закрытых артефактов сохранения, общие для родителя и изолированного файлового процесса.</summary>
public static class PrivateSaveArtifactProtocol
{
    /// <summary>Ограниченная скалярная запись владения без байтов документа и наборов метаданных изображений.</summary>
    public const int MaximumRecordBytes = 8192;
    /// <summary>Предел пакета закрытых команд и подтверждений.</summary>
    public const int MaximumMessageBytes = 16384;
    /// <summary>Максимум незавершённых записей операций, включая прерванные копии.</summary>
    public const int MaximumOperations = 256;
    /// <summary>Зарезервированный дисковый объём всех сохранённых описаний, включая копирование, прерванное до закрепления.</summary>
    public const long MaximumRetainedBytes = 4L * 1024 * 1024 * 1024;
    /// <summary>Предел одного сжатого файла; потоковая передача не выделяет такой объём памяти.</summary>
    public const long MaximumArtifactBytes = 1024L * 1024 * 1024;
    /// <summary>Буквальная отметка владения этого закрытого хранилища.</summary>
    public const string Marker = "DOCVIEW-SAVE-ARTIFACTS-v1";
    /// <summary>Место пользователя, независимое от временных областей редактирования и каталогов приложения и журналов.</summary>
    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "SaveArtifacts");

    /// <summary>Ограничивает право копирования и удаления хранилищем по умолчанию либо одним уникально названным тестовым каталогом TEMP.</summary>
    public static string ValidateRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || root.Length > 2048 || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException("Invalid private artifact scope.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetFullPath(DefaultRoot)), comparison)) return full;
        const string prefix = "docview-save-artifacts-";
        string name = Path.GetFileName(full);
        if (string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), comparison) &&
            name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out var id) && id != Guid.Empty)
            return full;
        throw new ArgumentException("Private artifact store is outside its owned scope.");
    }

    /// <summary>Проверяет реальные неизменные скалярные подтверждения без декодирования и доверия расширению имени файла.</summary>
    public static void ValidateDescriptor(PrivateSaveArtifactDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (descriptor.ArtifactId == Guid.Empty || descriptor.Format is not ("PDF" or "TIF") ||
            descriptor.Pages is < 1 or > SourcePreparationProtocol.MaximumPages || descriptor.Bytes is <= 0 or > MaximumArtifactBytes ||
            descriptor.Sha256 is null || descriptor.Sha256.Length != 64 || descriptor.Sha256.Any(value => !char.IsAsciiHexDigit(value)))
            throw new ArgumentException("Invalid private save artifact evidence.");
    }

    /// <summary>Отклоняет противоречивые версии, действия и исходные идентификаторы до работы с файловой системой.</summary>
    public static void Validate(PrivateSaveArtifactRequest request)
    {
        ArgumentNullException.ThrowIfNull(request); _ = ValidateRoot(request.Root);
        if (request.Artifact is { } artifact) ValidateDescriptor(artifact);
        bool valid = request.Action switch
        {
            "Copy" => request.Artifact is not null && request.SourceWorkspace is { Length: > 0 and <= 2048 } &&
                Path.IsPathFullyQualified(request.SourceWorkspace),
            "Read" => request.Artifact is not null && request.SourceWorkspace is null,
            "Delete" => request.SourceWorkspace is null,
            _ => false
        };
        if (request.Version != 1 || request.OperationId == Guid.Empty || !valid) throw new ArgumentException("Invalid private artifact command.");
    }

    /// <summary>Определяет только закрытый файл данной операции; переданное вызывающей стороной имя и рекурсивный путь не принимаются.</summary>
    public static string Resolve(string root, Guid operationId, PrivateSaveArtifactDescriptor artifact)
    {
        string full = ValidateRoot(root); ValidateDescriptor(artifact);
        if (operationId == Guid.Empty) throw new ArgumentException("An owned operation is required.");
        return Path.Combine(full, "Files", operationId.ToString("N") + "." + artifact.ArtifactId.ToString("N") + "." + artifact.Format);
    }
}
