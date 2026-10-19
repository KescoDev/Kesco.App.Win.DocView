namespace DocView.Imaging.Contracts;

/// <summary>Одна промежуточная файловая операция стенда; идентификатор архива — метка области, а не полномочия SQL.</summary>
/// <remarks>Trusted Infrastructure alone supplies roots over private stdin. The worker handles opaque native
/// files without document properties, SQL execution, source checkpoints or server completion claims.</remarks>
public sealed record PrivateArchiveStageRequest(string PrivateRoot, string StandRoot, int ArchiveId, string Action,
    Guid OperationId, PrivateSaveArtifactDescriptor? Artifact = null, int Version = 1, int? ImageId = null);

/// <summary>Подтверждение из замкнутого набора после независимой физической проверки и устойчивой записи владения.</summary>
public sealed record PrivateArchiveStageReply(Guid OperationId, Guid StageToken, bool Sealed = false,
    bool Removed = false, string? Error = null, int Version = 1)
{
    /// <summary>Необязательная числовая причина Windows только при ошибке; не меняет владение промежуточным файлом и подтверждение фиксации.</summary>
    public int? FileFailureHResult { get; init; }
}

/// <summary>Ограничивает ввод-вывод имитируемого архива именованными местами стенда и ограниченными непрозрачными подтверждениями владения.</summary>
public static class PrivateArchiveStageProtocol
{
    /// <summary>Существующий стенд SMB, созданный администратором; приложение не создаёт и не меняет общий ресурс.</summary>
    public const string StandUncRoot = @"\\localhost\DocViewMigration_SaveSim";
    /// <summary>Точное физическое соответствие того же выделенного стенда, а не импортированный архив тестовых данных.</summary>
    public const string StandLocalRoot = @"C:\docView_migration\TestArchive\SmbSaveSimulator";
    /// <summary>Отметка, проверяемая на существующем общем ресурсе и его физическом соответствии.</summary>
    public const string SmbMarker = "DOCVIEW-SMB-SAVE-SIM-v1";
    /// <summary>Отдельная отметка владения для уникально ограниченных тестовых архивов TEMP.</summary>
    public const string FixtureMarker = "DOCVIEW-SAVE-STAND-v1";
    /// <summary>Использует тот же ограниченный размер скалярного пакета, что закрытые команды владения артефактами.</summary>
    public const int MaximumMessageBytes = PrivateSaveArtifactProtocol.MaximumMessageBytes;

    /// <summary>Приводит к каноническому виду только разрешённые тестовые архивы, отклоняя произвольные общие UNC-ресурсы и реальные архивные корни.</summary>
    public static string ValidateStandRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || root.Length > 2048 || !Path.IsPathFullyQualified(root))
            throw new ArgumentException("Invalid stand archive scope.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (OperatingSystem.IsWindows() && (string.Equals(full, StandUncRoot, comparison) || string.Equals(full, StandLocalRoot, comparison)))
            return full;
        const string prefix = "docview-save-archive-";
        string name = Path.GetFileName(full);
        if (string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), comparison) &&
            name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out var id) && id != Guid.Empty)
            return full;
        throw new ArgumentException("Archive is outside the dedicated stand scope.");
    }

    /// <summary>Определяет только уже подготовленный стенд SMB; временные тестовые каталоги имеют собственные правила принятия во владение.</summary>
    public static bool IsSmbStand(string validatedRoot) => OperatingSystem.IsWindows() &&
        (string.Equals(validatedRoot, StandUncRoot, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(validatedRoot, StandLocalRoot, StringComparison.OrdinalIgnoreCase));

    /// <summary>Отклоняет неверные идентификаторы и действия до ввода-вывода отметок, каталогов и владения.</summary>
    public static void Validate(PrivateArchiveStageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = PrivateSaveArtifactProtocol.ValidateRoot(request.PrivateRoot); _ = ValidateStandRoot(request.StandRoot);
        if (request.Artifact is { } artifact) PrivateSaveArtifactProtocol.ValidateDescriptor(artifact);
        if (request.Version != 1 || request.OperationId == Guid.Empty || request.ArchiveId <= 0 || request.ImageId is not null ||
            request.Action is not ("Copy" or "Read" or "Delete") || request.Action != "Delete" && request.Artifact is null)
            throw new ArgumentException("Invalid stand staging command.");
    }

    /// <summary>Выводит совместимое с источником имя Temp из сохранённого промежуточного идентификатора, а не пользовательского текста.</summary>
    public static string Basename(Guid stageToken, PrivateSaveArtifactDescriptor artifact)
    {
        PrivateSaveArtifactProtocol.ValidateDescriptor(artifact);
        if (stageToken == Guid.Empty) throw new ArgumentException("An owned stage token is required.");
        return "~" + stageToken.ToString("D") + "." + artifact.Format;
    }

    /// <summary>Определяет только одну цель Temp стенда по GUID; вызывающая сторона всё ещё требует проверенного владения.</summary>
    public static string Resolve(string root, Guid stageToken, PrivateSaveArtifactDescriptor artifact) =>
        Path.Combine(ValidateStandRoot(root), "Temp", Basename(stageToken, artifact));

    /// <summary>Проверяет выбранный серверным каталогом реальный корень Windows без принятия каталога во владение и принятия псевдонима имитатора.</summary>
    /// <remarks>Trusted Infrastructure supplies this private location after SQL actor/archive admission. The worker
    /// separately rejects redirects and requires an existing archive. Validation grants no SQL or release authority.</remarks>
    public static string ValidateNativeRoot(string root)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(root) || root.Length > 2048 ||
            !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\?\", StringComparison.Ordinal) || root.StartsWith(@"\\.\", StringComparison.Ordinal))
            throw new ArgumentException("Invalid native archive scope.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        bool stand = false;
        try { _ = ValidateStandRoot(full); stand = true; } catch (ArgumentException) { }
        if (stand || string.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Native archive cannot use a simulator or drive root.");
        return full;
    }

    /// <summary>Отклоняет неверное реальное копирование, чтение, проверку и удаление до обращения к существующему архиву и исходному реестру владения.</summary>
    public static void ValidateNative(PrivateArchiveStageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = PrivateSaveArtifactProtocol.ValidateRoot(request.PrivateRoot); _ = ValidateNativeRoot(request.StandRoot);
        if (request.Artifact is { } artifact) PrivateSaveArtifactProtocol.ValidateDescriptor(artifact);
        if (request.Version != 1 || request.OperationId == Guid.Empty || request.ArchiveId <= 0 ||
            request.Action is not ("Copy" or "Read" or "Delete" or "Inspect") || request.Action != "Delete" && request.Artifact is null ||
            (request.Action == "Inspect" ? request.ImageId is not > 0 : request.ImageId is not null))
            throw new ArgumentException("Invalid native staging command.");
    }

    /// <summary>Определяет исходное имя реального Temp; существующая защищённая запись владения также должна совпадать.</summary>
    public static string ResolveNative(string root, Guid stageToken, PrivateSaveArtifactDescriptor artifact) =>
        Path.Combine(ValidateNativeRoot(root), "Temp", Basename(stageToken, artifact));

    /// <summary>Выводит только фактический положительный наблюдаемый идентификатор реального изображения по исходному правилу архивных имён.</summary>
    /// <remarks>The worker only reads this target; server movement remains exclusively in the original SQL/master RPC.</remarks>
    public static string ResolveNativeImage(string root, int imageId, PrivateSaveArtifactDescriptor artifact)
    {
        PrivateSaveArtifactProtocol.ValidateDescriptor(artifact);
        if (imageId <= 0) throw new ArgumentOutOfRangeException(nameof(imageId));
        string folder = (imageId / 10000).ToString(imageId < 10000000 ? "D4" : "D", System.Globalization.CultureInfo.InvariantCulture);
        string name = imageId.ToString(imageId < 10000000 ? "D8" : "D", System.Globalization.CultureInfo.InvariantCulture);
        return Path.Combine(ValidateNativeRoot(root), folder, name + "." + artifact.Format.ToLowerInvariant());
    }
}
