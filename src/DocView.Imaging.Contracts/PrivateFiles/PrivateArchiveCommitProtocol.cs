namespace DocView.Imaging.Contracts;

/// <summary>Неизменная публикация содержимого стенда только в файловой системе, без свойств документов и идентификаторов БД.</summary>
public sealed record PrivateArchiveCommitRequest(string PrivateRoot, string StandRoot, int ArchiveId, string Action,
    Guid OperationId, Guid StageToken, PrivateSaveArtifactDescriptor Artifact, int Version = 1);
/// <summary>Точное подтверждение физического содержимого, а не реальное сохранение документа и квитанция БД.</summary>
public sealed record PrivateArchiveCommitReply(Guid OperationId, bool Sealed = false, bool Removed = false,
    string? Error = null, int Version = 1);

/// <summary>Ограничивает неизменные окончательные файлы уже помеченным отдельным архивом и ограниченными скалярными командами.</summary>
public static class PrivateArchiveCommitProtocol
{
    /// <summary>Малый предел закрытой команды; содержимое передаётся потоком на диске, а не в пакете команды.</summary>
    public const int MaximumMessageBytes = PrivateArchiveStageProtocol.MaximumMessageBytes;

    /// <summary>Отклоняет неверные корень, действие и идентификатор до доступа к владению и файловой системе.</summary>
    public static void Validate(PrivateArchiveCommitRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = PrivateSaveArtifactProtocol.ValidateRoot(request.PrivateRoot);
        _ = PrivateArchiveStageProtocol.ValidateStandRoot(request.StandRoot);
        PrivateSaveArtifactProtocol.ValidateDescriptor(request.Artifact);
        if (request.Version != 1 || request.OperationId == Guid.Empty || request.StageToken == Guid.Empty || request.ArchiveId <= 0 ||
            request.Action is not ("Copy" or "Read" or "Delete")) throw new ArgumentException("Invalid stand canonical command.");
    }

    /// <summary>Определяет один неизменный файл операции; само физическое существование не подтверждает владение и завершение.</summary>
    public static string Resolve(string root, Guid operationId, PrivateSaveArtifactDescriptor artifact)
    {
        PrivateSaveArtifactProtocol.ValidateDescriptor(artifact);
        if (operationId == Guid.Empty) throw new ArgumentException("A canonical operation identity is required.");
        return Path.Combine(PrivateArchiveStageProtocol.ValidateStandRoot(root), "Saved", operationId.ToString("N") + "." + artifact.Format);
    }
}
