using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Собственный единственный обработчик SMTP устойчивых уведомлений. Атомарный захват исключает одновременную доставку несколькими средствами отрисовки.</summary>
internal sealed class ArchiveErrorMailDelivery60 : IAsyncDisposable
{
    private readonly string directory;
    private readonly Func<IErrorEmailTransport?> transportFactory;
    private readonly ILogger logger;
    private readonly Channel<string> pending = Channel.CreateBounded<string>(new BoundedChannelOptions(16)
        { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task consumer;
    private readonly object sync = new();
    private Task? stop;
    private bool configurationReported;

    internal ArchiveErrorMailDelivery60(string directory, Func<IErrorEmailTransport?> transportFactory, ILogger logger)
    {
        this.directory = directory; this.transportFactory = transportFactory; this.logger = logger;
        consumer = Task.Run(ConsumeAsync);
    }

    internal void Offer(string path)
    {
        if (!pending.Writer.TryWrite(path)) logger.LogWarning(new EventId(2120, "ArchiveMailDeferred"),
            "Archive mail remains durable pending; live delivery queue unavailable");
    }

    private async Task ConsumeAsync()
    {
        try
        {
            // Повторяются только незахваченные корневые записи. Отправляемые и неудачные записи автоматически не повторяются.
            if (Directory.Exists(directory))
                foreach (string path in Directory.EnumerateFiles(directory, "*.json").Take(128).ToArray())
                    await DeliverAsync(path).ConfigureAwait(false);
            await foreach (string path in pending.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
                await DeliverAsync(path).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            logger.LogWarning(new EventId(2121, "ArchiveMailConsumerStopped"),
                "Archive mail consumer stopped; pending records retained: {ExceptionType}", error.GetType().Name);
        }
        finally { pending.Writer.TryComplete(); }
    }

    private async Task DeliverAsync(string path)
    {
        string? claimed = null;
        JsonObject? record = null;
        try
        {
            lifetime.Token.ThrowIfCancellationRequested();
            var transport = transportFactory();
            if (transport is null)
            {
                if (!configurationReported)
                {
                    configurationReported = true;
                    logger.LogWarning(new EventId(2122, "ArchiveMailRegistrySettingsUnavailable"),
                        "Archive mail remains pending: registry SMTP settings unavailable or invalid");
                }
                return;
            }
            configurationReported = false;
            await using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous))
            {
                if (input.Length > 512 * 1024) throw new InvalidDataException("Mail record exceeds bound.");
                record = await JsonNode.ParseAsync(input, documentOptions: new JsonDocumentOptions { MaxDepth = 16 },
                    cancellationToken: lifetime.Token).ConfigureAwait(false) as JsonObject ?? throw new InvalidDataException("Invalid mail record.");
            }
            if (record["Status"]?.GetValue<string>() != "PendingConnector") return;
            var report = record["Report"]?.Deserialize<ErrorEmailReport>() ?? throw new InvalidDataException("Missing report.");
            Directory.CreateDirectory(Path.Combine(directory, "Sending"));
            string claimTarget = Path.Combine(directory, "Sending", Path.GetFileName(path));
            File.Move(path, claimTarget); // Только один потребитель может захватить этот элемент.
            claimed = claimTarget;
            record["Status"] = "Sending";
            await WriteAsync(claimed, record, lifetime.Token).ConfigureAwait(false);

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            bool acknowledged = false;
            try
            {
                var attempt = transport.SendAsync(report, deadline.Token);
                try { await attempt.WaitAsync(deadline.Token).ConfigureAwait(false); }
                catch
                {
                    if (!attempt.IsCompleted)
                    {
                        _ = attempt.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                        lifetime.Cancel(); // Адаптер, не реагирующий на отмену, не может вызвать параллельные попытки.
                    }
                    throw;
                }
                acknowledged = true;
                record["Status"] = "Sent"; record["DeliveredUtc"] = DateTimeOffset.UtcNow;
                await WriteAsync(claimed, record, CancellationToken.None).ConfigureAwait(false);
                Directory.CreateDirectory(Path.Combine(directory, "Sent"));
                File.Move(claimed, Path.Combine(directory, "Sent", Path.GetFileName(path)));
                logger.LogInformation(new EventId(2123, "ArchiveMailSent"), "Archive mismatch mail delivered: {ReportId}", report.ReportId);
            }
            catch (Exception error) when (!acknowledged)
            {
                // Ошибка или превышение срока SMTP возможны после принятия сервером. Автоматическая повторная отправка этой записи запрещена.
                record["Status"] = "DeliveryUnconfirmed"; record["FailureType"] = error.GetType().Name;
                await WriteAsync(claimed, record, CancellationToken.None).ConfigureAwait(false);
                Directory.CreateDirectory(Path.Combine(directory, "Failed"));
                File.Move(claimed, Path.Combine(directory, "Failed", Path.GetFileName(path)));
                logger.LogWarning(new EventId(2124, "ArchiveMailDeliveryUnconfirmed"),
                    "Archive mismatch mail delivery unconfirmed; no automatic retry: {ReportId}, {ExceptionType}", report.ReportId, error.GetType().Name);
            }
        }
        catch (FileNotFoundException) when (claimed is null) { } // Другой потребитель уже захватил запись.
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogWarning(new EventId(2125, "ArchiveMailRecordRetained"),
                "Archive mismatch mail record retained without retry: {ExceptionType}", error.GetType().Name);
        }
    }

    private static async Task WriteAsync(string path, JsonObject record, CancellationToken token)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, record, cancellationToken: token).ConfigureAwait(false);
                await stream.FlushAsync(token).ConfigureAwait(false); stream.Flush(true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public ValueTask DisposeAsync()
    {
        lock (sync) return new(stop ??= StopAsync());
    }
    private async Task StopAsync()
    {
        pending.Writer.TryComplete(); lifetime.CancelAfter(TimeSpan.FromSeconds(3));
        await consumer.ConfigureAwait(false); lifetime.Dispose();
    }
}
