using System.Diagnostics;
using System.Text;

namespace DocView.Infrastructure;

/// <summary>Доверенное демонстрационное пространство пользователя и сеанса, сохраняемое при перезапуске процесса и окна независимо от имён исходных файлов.</summary>
/// <remarks>Only explicit demo composition invokes this off the UI. This small configuration holds an opaque
/// GUID, never a save receipt, document or alternative operation store. Unknown configuration refuses reset.</remarks>
public static class PersistentDemoIncomingScope
{
    /// <summary>Определяет постоянную настроенную область и существующий каталог журнала доставки ограниченным локальным вводом-выводом.</summary>
    public static (Guid Scope, string DeliveryRoot) Open()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DocView", "DemoIncoming", "Actor1-Session" + Process.GetCurrentProcess().SessionId);
        Directory.CreateDirectory(root);
        for (var current = new DirectoryInfo(root); current is not null; current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Demo scope contains a redirected directory.");
        Guid scope;
        string? explicitScope = Environment.GetEnvironmentVariable("DOCVIEW_DEMO_INCOMING_SCOPE");
        if (explicitScope is not null)
        {
            if (!Guid.TryParseExact(explicitScope, "N", out scope) || scope == Guid.Empty)
                throw new ArgumentException("Invalid explicit demo scope.");
        }
        else
        {
            string path = Path.Combine(root, "scope.id");
            bool existing = File.Exists(path);
            using var file = new FileStream(path, existing ? FileMode.Open : FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64);
            if (!existing)
            {
                scope = Guid.NewGuid(); byte[] value = Encoding.ASCII.GetBytes(scope.ToString("N"));
                file.Write(value); file.Flush(true);
            }
            else
            {
                if (file.Length != 32) throw new InvalidDataException("Demo scope requires explicit repair.");
                byte[] value = new byte[32]; file.ReadExactly(value);
                if (!Guid.TryParseExact(Encoding.ASCII.GetString(value), "N", out scope) || scope == Guid.Empty)
                    throw new InvalidDataException("Demo scope requires explicit repair.");
            }
        }
        string delivery = Path.Combine(root, scope.ToString("N"));
        Directory.CreateDirectory(delivery);
        if ((File.GetAttributes(delivery) & FileAttributes.ReparsePoint) != 0) throw new IOException("Demo delivery directory redirected.");
        return (scope, delivery);
    }
}
