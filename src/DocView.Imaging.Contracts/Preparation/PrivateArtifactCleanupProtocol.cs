namespace DocView.Imaging.Contracts;

/// <summary>Закрытая цель очистки из принадлежащей владельцу рабочей области и непрозрачного идентификатора артефакта, а не произвольный список файлов.</summary>
/// <remarks>The parent generates a unique per-instance workspace and registers ownership before requesting cleanup.
/// Files are addressed by GUID plus the supported extension; the worker never recursively deletes anything.</remarks>
public sealed record PrivateArtifactCleanupRequest(string Workspace, Guid ArtifactId, string Format, int Version = 1);

/// <summary>Подтверждение очистки; отсутствие — идемпотентный успех, ошибка сохраняет владение родителя.</summary>
public sealed record PrivateArtifactCleanupReply(Guid ArtifactId, bool Removed, string? Error = null, int Version = 1)
{
    /// <summary>Необязательный ошибочный HRESULT Windows без имени файла и системного сообщения ошибки.</summary>
    public int? FileFailureHResult { get; init; }
}

/// <summary>Строгое определение цели, общее для рабочего процесса и адаптера рабочей копии.</summary>
public static class PrivateArtifactCleanupProtocol
{
    /// <summary>Возвращает единственный принадлежащий владельцу путь после проверки протокола, идентичности и формата.</summary>
    public static string Resolve(PrivateArtifactCleanupRequest request)
    {
        if (request.Version != 1 || string.IsNullOrWhiteSpace(request.Workspace) || request.Workspace.Length > 2048 ||
            !Path.IsPathFullyQualified(request.Workspace) || request.ArtifactId == Guid.Empty || !NativeSourceFormat.IsSupported(request.Format))
            throw new ArgumentException("Invalid private artifact cleanup target.");
        string root = Path.GetFullPath(request.Workspace), filename = request.ArtifactId.ToString("N") + NativeSourceFormat.Extension(request.Format);
        string target = Path.GetFullPath(Path.Combine(root, filename));
        if (!string.Equals(Path.GetDirectoryName(target), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Private artifact escaped its workspace.");
        return target;
    }
}
