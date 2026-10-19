using System.Diagnostics;
using DocView.Browser.Contracts;

namespace DocView.Infrastructure;

public static class WindowsWebLinkLauncher59
{
    /// <summary>One validated URI through the Windows association; no executable or concatenated arguments from page input.</summary>
    public static void Open(Uri uri)
    {
        _ = new BrowserExternalLink59(Guid.NewGuid(), uri.AbsoluteUri).Validate();
        using var opened = Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
    }
}
