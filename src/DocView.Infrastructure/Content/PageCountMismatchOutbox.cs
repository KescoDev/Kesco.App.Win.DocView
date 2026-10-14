using System.Text.Json;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Durable notification awaiting the future mail connector; it is never marked sent by the stub.</summary>
public sealed record PageCountMismatchNotice(int ImageId, int DatabasePages, int ActualPages, long? Bytes, Guid CopyId,
    long? ActualBytes = null);

/// <summary>Attempts durable mismatch mail admission, subject to legacy repeat suppression; callers handle storage failure separately from display.</summary>
public interface IPageCountMismatchOutbox
{
    /// <summary>Completes after durable admission or suppression within the legacy 20-minute window.</summary>
    Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token);
}

/// <summary>Local pending-mail connector stub. Contains scalar diagnostics, never a document attachment or SMB credentials.</summary>
public sealed class FilePageCountMismatchOutbox(string directory, TimeProvider? timeProvider = null) : IPageCountMismatchOutbox
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, DateTimeOffset> recent = new(StringComparer.InvariantCultureIgnoreCase);
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    /// <summary>Stable per-user location, independent of run-log retention.</summary>
    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DocView", "PendingErrorMail", "ArchiveMetadataMismatch");

    /// <inheritdoc />
    public async Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token)
    {
        if (notice.ImageId <= 0 || notice.DatabasePages <= 0 || notice.ActualPages <= 0 || notice.CopyId == Guid.Empty)
            throw new ArgumentException("Invalid mismatch notification.");
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            // Legacy LogModule: host/user/function/subject, case-insensitive, 20 minutes from first report.
            // Its user field actually reads Computer; retain that behavior. Image ID is body data, not the key.
            string reason = notice.Bytes != notice.ActualBytes && notice.ActualBytes is not null ? "ArchiveMetadataMismatch" : "PageCountMismatch";
            string identity = Environment.MachineName + "\n" + Environment.MachineName + "\nProcessPageRenderer.RenderArchiveCompatibleAsync\nError [DocView]DocView.Archive:" + reason;
            var now = clock.GetUtcNow();
            foreach (var old in recent.Where(item => item.Value <= now.AddMinutes(-20)).Select(item => item.Key).ToArray()) recent.Remove(old);
            if (recent.ContainsKey(identity)) return;
            // All disk access is off the caller's Dispatcher; atomic rename publishes a complete JSON record.
            await Task.Run(async () =>
            {
                Directory.CreateDirectory(directory);
                string key = Guid.NewGuid().ToString("N");
                string target = Path.Combine(directory, key + ".json");
                string pending = Path.Combine(directory, key + "." + Guid.NewGuid().ToString("N") + ".tmp");
                var settings = LegacyArchiveErrorMailSettings60.Read();
                var report = new ErrorEmailReport(Guid.NewGuid(), DateTimeOffset.UtcNow, "DocView.Archive", LogLevel.Error, 2117,
                    reason, new Dictionary<string, string>
                    {
                        ["ImageId"] = notice.ImageId.ToString(CultureInfo.InvariantCulture),
                        ["DatabasePages"] = notice.DatabasePages.ToString(CultureInfo.InvariantCulture),
                        ["ActualPages"] = notice.ActualPages.ToString(CultureInfo.InvariantCulture),
                        ["Bytes"] = notice.Bytes?.ToString(CultureInfo.InvariantCulture) ?? "Unknown",
                        ["ActualBytes"] = notice.ActualBytes?.ToString(CultureInfo.InvariantCulture) ?? "Unknown",
                        ["CopyId"] = notice.CopyId.ToString(),
                        ["Action"] = "Open archive image using actual file metadata; database metadata remains unchanged"
                    }, "SourceMetadata mismatch reported by imaging worker");
                try
                {
                    await using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096,
                        FileOptions.Asynchronous | FileOptions.WriteThrough))
                    {
                        await JsonSerializer.SerializeAsync(file, new { Status = "PendingConnector", DetectedUtc = report.TimestampUtc,
                            ApplicationVersion = typeof(FilePageCountMismatchOutbox).Assembly.GetName().Version?.ToString(), Notice = notice,
                            Report = report, Mail = new { Transport = "SMTP", SenderDisplayName = "DocView",
                                SettingsSource = @"HKCU\Software\Kesco", settings.SmtpServer,
                                From = settings.SupportEmail, To = settings.SupportEmail,
                                AddressPolicy = "LegacySupportAddressAsSenderAndRecipient", BodyEncoding = "UTF-8", IsBodyHtml = true,
                                Subject = report.Subject, HtmlBody = report.ToHtml() } }, cancellationToken: token);
                        await file.FlushAsync(token); file.Flush(true);
                    }
                    File.Move(pending, target);
                }
                finally { if (File.Exists(pending)) File.Delete(pending); }
            }, token).ConfigureAwait(false);
            recent[identity] = now;
        }
        finally { gate.Release(); }
    }
}
