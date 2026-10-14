using Microsoft.Win32;

namespace DocView.Infrastructure;

/// <summary>Legacy LogModule settings. Reading these values never enables the mail connector.</summary>
public sealed record LegacyArchiveErrorMailSettings60(string? SmtpServer, string? SupportEmail)
{
    public const string RegistryPath = @"Software\Kesco";

    public static LegacyArchiveErrorMailSettings60 Read()
    {
        if (!OperatingSystem.IsWindows()) return new(null, null);
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath, writable: false);
            return new(key?.GetValue("SmtpServer") as string, key?.GetValue("Email_support") as string);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Missing/inaccessible settings leave the durable item pending for the future connector.
            return new(null, null);
        }
    }
}
