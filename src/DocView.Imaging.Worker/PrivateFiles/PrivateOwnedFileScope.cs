using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace DocView.Imaging.Worker;

/// <summary>Общие проверки владения и разрешений изолированных закрытых журналов и устойчивых артефактов сохранения.</summary>
/// <remarks>Callers first validate their own narrow root scope. Only an empty directory may be adopted;
/// marker/permissions apply to that owned root, never machine accounts or arbitrary document folders.
/// Derived entries reject reparse points before read/write/delete. No recursive cleanup is provided.</remarks>
internal static class PrivateOwnedFileScope
{
    /// <summary>Принимает пустой проверенный корень во владение и проверяет точную буквальную отметку каждой операции.</summary>
    internal static void Initialize(string root, string markerName, string markerValue)
    {
        RejectAncestors(root);
        string marker = Path.Combine(root, markerName); RejectReparse(marker);
        byte[] expected = Encoding.UTF8.GetBytes(markerValue);
        if (!Directory.Exists(root)) Directory.CreateDirectory(root);
        if (!File.Exists(marker))
        {
            if (Directory.EnumerateFileSystemEntries(root).Any()) throw new InvalidDataException("Cannot adopt nonempty private root.");
            RestrictPermissions(root);
            try
            {
                using var output = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                output.Write(expected); output.Flush(flushToDisk: true);
            }
            catch (IOException) when (File.Exists(marker)) { }
        }
        using var input = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != expected.Length) throw new InvalidDataException("Invalid private ownership marker.");
        byte[] actual = new byte[expected.Length]; input.ReadExactly(actual);
        if (!actual.AsSpan().SequenceEqual(expected)) throw new InvalidDataException("Invalid private ownership marker.");
    }

    /// <summary>Создаёт вычисленный подкаталог без перехода по существующему перенаправлению.</summary>
    internal static void EnsureDirectory(string path) { RejectReparse(path); Directory.CreateDirectory(path); }

    /// <summary>Отклоняет перенаправленные родительские каталоги до принятия закрытой отметки и заимствования источника.</summary>
    internal static void RejectAncestors(string root)
    {
        for (DirectoryInfo? directory = new(root); directory is not null; directory = directory.Parent) RejectReparse(directory.FullName);
    }

    /// <summary>Отклоняет перенаправленные файлы и каталоги до чтения, замены и удаления собственной записи.</summary>
    internal static void RejectReparse(string path)
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Private storage refuses redirected entries.");
    }

    /// <summary>Ограничивает только новый принятый закрытый корень; унаследованные потомки сохраняют эти права.</summary>
    private static void RestrictPermissions(string root)
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = WindowsIdentity.GetCurrent();
            var user = identity.User ?? throw new UnauthorizedAccessException("No current user identity.");
            var security = new DirectorySecurity(); security.SetAccessRuleProtection(true, false); security.SetOwner(user);
            foreach (var sid in new[] { user, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
                security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(root).SetAccessControl(security);
        }
        else File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
