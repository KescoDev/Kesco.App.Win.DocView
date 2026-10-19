using System.IO.Pipes;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Закрытая ограниченная команда рабочего процесса; настроенная область задаётся один раз и не принимается из выбора списка.</summary>
public sealed record IncomingWorkerCommand(string Operation, string? Directory = null, IncomingFolderKind Kind = default,
    Guid SourceId = default, string? Staging = null, string? Continuation = null, string? Name = null,
    IncomingFile? File = null, Guid Key = default, bool RecursiveWatch = false, IncomingFileSort? Sort = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(IncomingWorkerCommand);
}

/// <summary>Типизированный ответ; исходные метаданные файлов являются закрытыми предметными данными и не журналируются.</summary>
public sealed record IncomingWorkerResponse(DeliveryIssue Issue, IncomingFilePage? Page = null, IncomingFile? File = null, Guid Key = default, IncomingDirectoryPage? Directories = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(IncomingWorkerResponse);
}

/// <summary>Точка входа помощника сетевых файлов до запуска основного приложения; все способные зависнуть системные вызовы UNC остаются в этом процессе.</summary>
public static class IncomingFileWorker
{
    /// <summary>Владеет одной областью, одним писателем событий и не более 100 исходными дескрипторами. Родительские задание и сроки контролируют все вызовы ОС.</summary>
    public static async Task<int> RunAsync(string controlName, string eventsName)
    {
        if (!ValidPipe(controlName) || !ValidPipe(eventsName)) return 2;
        await using var control = new NamedPipeClientStream(".", controlName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await using var events = new NamedPipeClientStream(".", eventsName, PipeDirection.Out, PipeOptions.Asynchronous);
        using var lifetime = new CancellationTokenSource();
        await control.ConnectAsync(10000, lifetime.Token).ConfigureAwait(false);
        await events.ConnectAsync(10000, lifetime.Token).ConfigureAwait(false);
        var init = await NativePrintProtocol.ReadAsync<IncomingWorkerCommand>(control, lifetime.Token).ConfigureAwait(false);
        if (init.Operation != "init" || init.Directory is null || !init.Directory.StartsWith("\\\\", StringComparison.Ordinal) ||
            init.Directory.StartsWith("\\\\?", StringComparison.Ordinal) || init.Directory.StartsWith("\\\\.", StringComparison.Ordinal) ||
            init.Staging is null || !Path.IsPathFullyQualified(init.Staging) || init.Staging.StartsWith("\\\\", StringComparison.Ordinal) ||
            !new DirectoryInfo(init.Staging).Name.StartsWith("docview-incoming-", StringComparison.Ordinal)) return 2;
        DirectoryIncomingFileSource initialized;
        try { initialized = new DirectoryIncomingFileSource(init.Directory, init.Kind, init.SourceId, null, true, recursiveWatch: init.RecursiveWatch); }
        catch (UnauthorizedAccessException)
        {
            await NativePrintProtocol.WriteAsync(control, new IncomingWorkerResponse(DeliveryIssue.Denied), lifetime.Token).ConfigureAwait(false);
            return 3;
        }
        await using var source = initialized;
        var holds = new Dictionary<Guid, IIncomingFileRead>(); long bytesHeld = 0;
        await NativePrintProtocol.WriteAsync(control, new IncomingWorkerResponse(DeliveryIssue.None), lifetime.Token).ConfigureAwait(false);
        var watch = WatchAsync();
        try
        {
            while (true)
            {
                var command = await NativePrintProtocol.ReadAsync<IncomingWorkerCommand>(control, lifetime.Token).ConfigureAwait(false);
                IncomingWorkerResponse response;
                try
                {
                    response = command.Operation switch
                    {
                        "list" => new(DeliveryIssue.None, Page: await source.ListSortedAsync(command.Sort ?? IncomingFileSort.Default, command.Continuation, lifetime.Token).ConfigureAwait(false)),
                        "find" => new(DeliveryIssue.None, File: await source.FindAsync(command.Name!, lifetime.Token).ConfigureAwait(false)),
                        "folders" => new(DeliveryIssue.None, Directories: await source.ReadDirectoriesAsync(command.Continuation, lifetime.Token).ConfigureAwait(false)),
                        "open" => await OpenAsync(command.File!).ConfigureAwait(false),
                        "release" => await ReleaseAsync(command.Key).ConfigureAwait(false),
                        "watch" => new(DeliveryIssue.None),
                        "close" => new(DeliveryIssue.None),
                        _ => new(DeliveryIssue.Invalid)
                    };
                }
                catch (DeliveryRefusalException refusal) { response = new(refusal.Issue); }
                catch { response = new(DeliveryIssue.Unavailable); }
                await NativePrintProtocol.WriteAsync(control, response, lifetime.Token).ConfigureAwait(false);
                if (command.Operation == "close") break;
            }
        }
        finally
        {
            await lifetime.CancelAsync().ConfigureAwait(false);
            foreach (var hold in holds.Values) await hold.DisposeAsync().ConfigureAwait(false);
            try { await watch.ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
        return 0;

        async Task WatchAsync()
        {
            await foreach (var change in source.ChangesAsync(lifetime.Token).ConfigureAwait(false))
            {
                await NativePrintProtocol.WriteAsync(events, init.RecursiveWatch ? change : new IncomingFileChange(IncomingChangeKind.RescanRequired, null), lifetime.Token).ConfigureAwait(false);
            }
        }
        async ValueTask<IncomingWorkerResponse> OpenAsync(IncomingFile file)
        {
            if (file is null || holds.Count >= 100 || file.Length is <= 0 or > 1024L * 1024 * 1024 ||
                bytesHeld + file.Length > 1024L * 1024 * 1024) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            var held = await source.OpenReadyAsync(file, lifetime.Token).ConfigureAwait(false);
            Guid key = Guid.NewGuid(); string path = Path.Combine(init.Staging, key.ToString("N") + ".blob");
            bool transferred = false, created = false;
            try
            {
                await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
                {
                    created = true;
                    var buffer = new byte[65536]; long copied = 0; int count;
                    while ((count = await held.Content.ReadAsync(buffer, lifetime.Token).ConfigureAwait(false)) != 0)
                    {
                        copied += count;
                        if (copied > file.Length) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                        await output.WriteAsync(buffer.AsMemory(0, count), lifetime.Token).ConfigureAwait(false);
                    }
                    if (copied != file.Length) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                    await output.FlushAsync(lifetime.Token).ConfigureAwait(false);
                }
                holds.Add(key, held); bytesHeld += file.Length; transferred = true;
                return new(DeliveryIssue.None, File: held.File, Key: key);
            }
            finally
            {
                if (!transferred)
                { await held.DisposeAsync().ConfigureAwait(false); if (created) File.Delete(path); }
            }
        }
        async ValueTask<IncomingWorkerResponse> ReleaseAsync(Guid key)
        {
            if (holds.TryGetValue(key, out var held))
            { await held.DisposeAsync().ConfigureAwait(false); holds.Remove(key); bytesHeld -= held.File.Length; }
            return new(DeliveryIssue.None);
        }
    }

    private static bool ValidPipe(string name) => name is { Length: 57 } && name.StartsWith("docview-network-incoming-", StringComparison.Ordinal) &&
        Guid.TryParseExact(name[25..], "N", out _);
}
