using System.Text.Json;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Устойчивые архивные уведомления с необязательной собственной доставкой SMTP по реестру.</summary>
public sealed record PageCountMismatchNotice(int ImageId, int DatabasePages, int ActualPages, long? Bytes, Guid CopyId,
    long? ActualBytes = null);

/// <summary>Пытается устойчиво принять письмо о несовпадении с прежним подавлением повторов; ошибки хранения вызывающая сторона обрабатывает отдельно от отображения.</summary>
public interface IPageCountMismatchOutbox
{
    /// <summary>Завершается после устойчивого принятия либо подавления в прежнем двадцатиминутном окне.</summary>
    Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token);
}

/// <summary>Устойчивый приём почты с необязательным обработчиком SMTP. Содержит скалярную диагностику без вложений и учётных данных SMB.</summary>
public sealed class FilePageCountMismatchOutbox(string directory, TimeProvider? timeProvider = null,
    Func<IErrorEmailTransport?>? deliveryTransportFactory = null, ILogger? deliveryLogger = null) : IPageCountMismatchOutbox, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, DateTimeOffset> recent = new(StringComparer.InvariantCultureIgnoreCase);
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly ArchiveErrorMailDelivery60? delivery = deliveryTransportFactory is null ? null : new(directory,
        deliveryTransportFactory, deliveryLogger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
    private readonly object shutdownSync = new();
    private Task? shutdown;
    /// <summary>Постоянное место пользователя, независимое от срока хранения журналов запуска.</summary>
    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DocView", "PendingErrorMail", "ArchiveMetadataMismatch");

    /// <summary>Рабочее подключение по реестру; прежние правила не требуют признака включения JSON и учётных данных SMTP.</summary>
    public static FilePageCountMismatchOutbox CreateRegistryConnected(ILogger logger) => new(DefaultDirectory,
        deliveryTransportFactory: LegacyArchiveErrorMailTransport60.FromRegistry, deliveryLogger: logger);

    /// <inheritdoc />
    public async Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token)
    {
        if (notice.ImageId <= 0 || notice.DatabasePages <= 0 || notice.ActualPages <= 0 || notice.CopyId == Guid.Empty)
            throw new ArgumentException("Invalid mismatch notification.");
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            // Прежний LogModule: узел, пользователь, функция, тема; без учёта регистра, 20 минут с первого сообщения.
            // Поле пользователя на самом деле читает Computer; сохраняем поведение. Идентификатор изображения — данные тела, не ключ.
            string reason = notice.Bytes != notice.ActualBytes && notice.ActualBytes is not null ? "ArchiveMetadataMismatch" : "PageCountMismatch";
            string identity = Environment.MachineName + "\n" + Environment.MachineName + "\nProcessPageRenderer.RenderArchiveCompatibleAsync\nError [DocView]DocView.Archive:" + reason;
            var now = clock.GetUtcNow();
            foreach (var old in recent.Where(item => item.Value <= now.AddMinutes(-20)).Select(item => item.Key).ToArray()) recent.Remove(old);
            if (recent.ContainsKey(identity)) return;
            // Все обращения к диску выполняются вне Dispatcher вызывающего; атомарное переименование публикует полную запись JSON.
            string? published = null;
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
                    published = target;
                }
                finally { if (File.Exists(pending)) File.Delete(pending); }
            }, token).ConfigureAwait(false);
            recent[identity] = now;
            if (published is not null) delivery?.Offer(published);
        }
        finally { gate.Release(); }
    }

    /// <summary>Дожидается собственного обработчика SMTP, затем отменяет незавершённую передачу через три секунды.</summary>
    public ValueTask DisposeAsync()
    {
        lock (shutdownSync) return new(shutdown ??= StopDeliveryAsync());
    }
    private async Task StopDeliveryAsync()
    { if (delivery is not null) await delivery.DisposeAsync().ConfigureAwait(false); }
}
