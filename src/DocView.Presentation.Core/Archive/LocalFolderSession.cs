using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Один владелец ограниченного чтения и наблюдения папки; никогда не импортирует, не пишет и не удаляет файл.</summary>
public sealed class LocalFolderSession : IAsyncDisposable
{
    private readonly IIncomingFileSource source;
    private readonly Func<Func<Task>, Task> dispatch;
    private readonly Action changed;
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Channel<bool> invalidations = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly Task watch, consumer;
    private string? filesContinuation, directoriesContinuation;
    private string? selectedRelativeName;
    private readonly bool readAllPages;
    private readonly Func<CancellationToken, Task>? afterChanged;
    private CancellationTokenSource? activeRead;
    private long generation;
    private int loadedFilePages, loadedDirectoryPages;
    public IncomingFileSort Sort { get; private set; } = IncomingFileSort.Default;
    public async Task SortAsync(IncomingFileSort sort, CancellationToken token)
    {
        sort.Validate();
        if (source is not IIncomingFileSortedSource) throw new NotSupportedException("Source does not support global file sorting.");
        Sort = sort; generation++; activeRead?.Cancel(); loadedFilePages = loadedDirectoryPages = 0;
        await ReadAsync(false, token);
    }
    public string Directory { get; }
    public IReadOnlyList<LocalFileNavigationNode> Entries { get; private set; } = [];
    public string Error { get; private set; } = "";
    public bool HasMore => filesContinuation is not null || directoriesContinuation is not null;
    public LocalFolderSession(string directory, IIncomingFileSource source, Func<Func<Task>, Task> dispatch, Action changed, bool readAllPages = false,
        Func<CancellationToken, Task>? afterChanged = null)
    {
        Directory = Path.GetFullPath(directory); this.source = source; this.dispatch = dispatch; this.changed = changed;
        this.readAllPages = readAllPages;
        this.afterChanged = afterChanged;
        watch = WatchAsync(); consumer = ConsumeAsync();
    }
    public Task RefreshAsync(CancellationToken token) => ReadAsync(false, token);
    /// <summary>Сохраняет явно открытый файл, даже если он выходит за пределы первой ограниченной страницы.</summary>
    public async Task SelectFileAsync(string relativeName, CancellationToken token)
    {
        if (Path.GetFileName(relativeName) != relativeName) throw new ArgumentException("Immediate filename required.", nameof(relativeName));
        selectedRelativeName = relativeName;
        await ReadAsync(true, token, readPages: false);
    }
    public Task NextAsync(CancellationToken token) => HasMore ? ReadAsync(true, token) : Task.CompletedTask;
    private async Task ReadAsync(bool append, CancellationToken token, bool readPages = true)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        linked.CancelAfter(TimeSpan.FromSeconds(30));
        long revision = generation; var sort = Sort;
        await gate.WaitAsync(linked.Token);
        try
        {
            if (revision != generation) return;
            activeRead = linked;
            var rows = append ? Entries.ToList() : new List<LocalFileNavigationNode>();
            int filePages = append ? loadedFilePages : 0, directoryPages = append ? loadedDirectoryPages : 0;
            int fileTarget = Math.Max(1,loadedFilePages), directoryTarget = Math.Max(1,loadedDirectoryPages);
            string? nextFiles = filesContinuation, nextDirectories = directoriesContinuation;
            if (readPages && (!append || filesContinuation is not null))
            {
                nextFiles = append ? filesContinuation : null;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                do
                {
                    var page = source is IIncomingFileSortedSource ordered
                        ? await ordered.ListSortedAsync(sort, nextFiles, linked.Token)
                        : await source.ListAsync(nextFiles, linked.Token);
                    rows.AddRange(page.Items.Select(file => new LocalFileNavigationNode(Path.Combine(Directory, file.RelativeName), false) { File = file }));
                    filePages++;
                    nextFiles = page.Continuation;
                    if (nextFiles is not null && !seen.Add(nextFiles)) throw new InvalidDataException("Repeated file cursor.");
                } while (nextFiles is not null && (readAllPages || !append && filePages < fileTarget));
            }
            if (readPages && source is IIncomingFolderBrowser folders && (!append || directoriesContinuation is not null))
            {
                nextDirectories = append ? directoriesContinuation : null;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                do
                {
                    var page = await folders.ReadDirectoriesAsync(nextDirectories, linked.Token);
                    rows.AddRange(page.Items.Select(folder => new LocalFileNavigationNode(Path.Combine(Directory, folder.Name), true)));
                    directoryPages++;
                    nextDirectories = page.Continuation;
                    if (nextDirectories is not null && !seen.Add(nextDirectories)) throw new InvalidDataException("Repeated directory cursor.");
                } while (nextDirectories is not null && (readAllPages || !append && directoryPages < directoryTarget));
            }
            if (selectedRelativeName is { } selected && !rows.Any(row => string.Equals(Path.GetFileName(row.FullPath), selected, StringComparison.OrdinalIgnoreCase)))
            {
                var file = await source.FindAsync(selected, linked.Token);
                if (file is not null) rows.Add(new LocalFileNavigationNode(Path.Combine(Directory, file.RelativeName), false) { File = file });
            }
            linked.Token.ThrowIfCancellationRequested();
            if (revision != generation) return;
            // Поставщики применяют тот же общий порядок до разбиения на порции. Явно найденный файл может
            // находиться за текущим указателем; помещаем его согласно этому порядку без смены указателя.
            var nextEntries = rows.DistinctBy(row => row.FullPath, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(row => row.IsDirectory)
                .ThenBy(row => row, Comparer<LocalFileNavigationNode>.Create((left, right) =>
                    left.File is { } a && right.File is { } b ? sort.Compare(a,b) : StringComparer.OrdinalIgnoreCase.Compare(left.Caption,right.Caption))).ToArray();
            bool entriesChanged = nextEntries.Length != Entries.Count || nextEntries.Where((row, index) =>
                index >= Entries.Count || row.IsDirectory != Entries[index].IsDirectory ||
                !string.Equals(row.FullPath, Entries[index].FullPath, StringComparison.OrdinalIgnoreCase) ||
                row.File != Entries[index].File).Any();
            bool notify = entriesChanged || nextFiles != filesContinuation || nextDirectories != directoriesContinuation || Error.Length != 0;
            // Наблюдатели сообщают и о посторонних файлах. Сохраняем источник элементов и выделение,
            // если полное чтение метаданных не обнаружило видимых изменений.
            if (entriesChanged) Entries = nextEntries;
            filesContinuation = nextFiles; directoriesContinuation = nextDirectories; Error = "";
            if (readPages) { loadedFilePages = filePages; loadedDirectoryPages = directoryPages; }
            if (notify) { changed(); if (afterChanged is not null) await afterChanged(linked.Token); }
        }
        finally { if (ReferenceEquals(activeRead, linked)) activeRead = null; gate.Release(); }
    }
    private async Task WatchAsync()
    {
        try
        {
            await foreach (var _ in source.ChangesAsync(lifetime.Token).ConfigureAwait(false)) invalidations.Writer.TryWrite(true);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch { invalidations.Writer.TryWrite(true); }
    }
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var _ in invalidations.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
                await dispatch(async () =>
                {
                    try { await RefreshAsync(lifetime.Token); }
                    catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
                    catch { Entries = []; Error = "Папка недоступна. Обновите после восстановления доступа."; changed(); }
                }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel(); invalidations.Writer.TryComplete();
        await Task.WhenAll(watch, consumer);
        await gate.WaitAsync();
        try { await source.DisposeAsync(); Entries = []; }
        finally { gate.Release(); lifetime.Dispose(); }
    }
}
