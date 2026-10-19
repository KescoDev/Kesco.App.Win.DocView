using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Один закрытый для пользователя промежуточный каталог отрисовки с точной отметкой и конечным перечнем собственной очистки.</summary>
public sealed class ElectronicFormRenderScope : IDisposable
{
    private readonly ElectronicFormReportCommand command;
    private readonly int actor;
    private bool disposed;
    /// <summary>Закрытый каталог области, передаваемый только по защищённому каналу собственного рабочего процесса.</summary>
    public string Directory { get; }
    /// <summary>Единственное допустимое имя выходного файла отрисовки.</summary>
    public string OutputPath => Path.Combine(Directory, "report.tif");
    /// <summary>Создаёт уникальный локальный каталог с явным ACL текущего пользователя до запроса отчёта.</summary>
    public ElectronicFormRenderScope(ElectronicFormReportCommand command, int actor)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        command.Validate(); if (actor <= 0) throw new ArgumentException("Native actor required.");
        this.command = command; this.actor = actor;
        var root = new DirectoryInfo(Path.GetFullPath(Path.GetTempPath()));
        if ((root.Attributes & FileAttributes.ReparsePoint) != 0 || root.FullName.StartsWith("\\\\", StringComparison.Ordinal))
            throw new IOException("Unsafe renderer staging root.");
        Directory = Path.Combine(root.FullName, "docview-eform-render-" + command.ScopeId.ToString("N"));
        var security = new DirectorySecurity(); security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        if (System.IO.Directory.Exists(Directory)) throw new IOException("Renderer scope already exists.");
        new DirectoryInfo(Directory).Create(security);
        try
        {
            using var marker = new FileStream(Path.Combine(Directory, "scope.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(marker, new Marker(command.ScopeId, command.DocumentId, command.FormId, actor, command.VersionFingerprint)); marker.Flush(true);
        }
        catch
        {
            // Этот конструктор создал уникальный пустой каталог с защитой ACL; рабочий процесс не отправлялся.
            var owned = new DirectoryInfo(Directory);
            if ((owned.Attributes & FileAttributes.ReparsePoint) != 0 || owned.EnumerateFileSystemInfos().Any(file => file.Name != "scope.json" || (file.Attributes & FileAttributes.ReparsePoint) != 0))
                throw new IOException("Renderer construction cleanup debt.");
            File.Delete(Path.Combine(Directory, "scope.json")); owned.Delete(false); throw;
        }
    }
    /// <summary>Рабочий процесс и родитель проверяют точную идентичность области и отклоняют ссылки и неожиданные файлы.</summary>
    public static void Validate(string directory, ElectronicFormReportCommand command, int actor)
    {
        if (!Path.IsPathFullyQualified(directory) || directory.StartsWith("\\\\", StringComparison.Ordinal)) throw new InvalidDataException("Invalid renderer directory.");
        var info = new DirectoryInfo(directory);
        if (info.Name != "docview-eform-render-" + command.ScopeId.ToString("N") ||
            !string.Equals(info.Parent?.FullName.TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
            (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Invalid renderer scope.");
        foreach (var file in info.EnumerateFileSystemInfos())
            if (file.Name is not ("scope.json" or "report.tif") || file is not FileInfo || (file.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Unexpected renderer inventory.");
        var markerInfo = new FileInfo(Path.Combine(info.FullName, "scope.json"));
        if (markerInfo.Length is <= 0 or > 2048) throw new InvalidDataException("Invalid scope marker.");
        using var input = markerInfo.OpenRead(); var marker = JsonSerializer.Deserialize<Marker>(input);
        if (marker != new Marker(command.ScopeId, command.DocumentId, command.FormId, actor, command.VersionFingerprint))
            throw new InvalidDataException("Mismatched renderer ownership.");
    }
    /// <summary>Удаляет только два известных файла проверенной области, затем её пустой каталог; ошибка остаётся наблюдаемой.</summary>
    public void Dispose()
    {
        if (disposed) return; Validate(Directory, command, actor);
        File.Delete(OutputPath); File.Delete(Path.Combine(Directory, "scope.json")); System.IO.Directory.Delete(Directory, false); disposed = true;
    }
    private sealed record Marker(Guid ScopeId, int DocumentId, int FormId, int ActorId, string VersionFingerprint);
}
