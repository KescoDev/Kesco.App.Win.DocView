using System.Diagnostics;
using DocView.Browser.Contracts;

namespace DocView.Infrastructure;

public static class WindowsWebLinkLauncher59
{
    /// <summary>Один проверенный URI через ассоциацию Windows; ввод страницы не задаёт исполняемый файл и объединённые аргументы.</summary>
    public static void Open(Uri uri)
    {
        _ = new BrowserExternalLink59(Guid.NewGuid(), uri.AbsoluteUri).Validate();
        using var opened = Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
    }
}
