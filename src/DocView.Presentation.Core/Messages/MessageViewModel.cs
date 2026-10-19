using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Контроллер MVVM пассивной панели сообщений; выбор фиксируется после проверки карточки метаданных архивом.</summary>
/// <remarks>All entry points and notifications belong to the owning presentation context. One consumer starts lazily there.
/// The bounded channel holds only the latest pending read; producers drop/complete superseded jobs and cancel the active read.
/// No polling or retry. Every returned task completes, including dropped jobs; Dispose cancels and drains the consumer.
/// Providers may ignore cancellation, but revision checks prevent stale results and concurrency remains one.</remarks>
public sealed partial class MessageViewModel(MessageBrowser browser, Func<int>? getUtcOffsetHours = null) : INotifyPropertyChanged, IAsyncDisposable
{
    // Existing message adapters use the current local whole-hour display offset, not historical DST conversion.
    private readonly Func<int> utcOffsetHours = getUtcOffsetHours ?? (() => TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).Hours);
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(1)
    { SingleReader = false, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private Task? consumer, disposal;
    private Job? active;
    private DocumentReadContext? folder;
    private int documentId;
    private long revision;
    private bool disposed;
    /// <summary>Только видимая ограниченная страница; очищается сразу при устаревании её выбора или страницы.</summary>
    public IReadOnlyList<DocumentMessage> Items { get; private set; } = [];
    /// <summary>Скрытые панели сохраняют идентификатор выбора, но не выполняют чтений.</summary>
    public bool IsVisible { get; private set; } = true;
    /// <summary>Зафиксированный идентификатор документа привязан; этот факт представления не доказывает текущие полномочия.</summary>
    public bool HasContext => folder is not null && documentId > 0;
    /// <summary>Последняя запрошенная страница ещё не загружена.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Начало запрошенной страницы в серверном порядке.</summary>
    public int Offset { get; private set; }
    /// <summary>Разрешает навигацию вперёд после обнаружения строки следующей страницы.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Безопасное состояние отсутствия данных, загрузки, ошибки или доступности; не раскрывает сообщения поставщика.</summary>
    public string Status { get; private set; } = "Выберите один документ.";
    /// <summary>Отслеживается пассивным представлением WPF в собственном контексте.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Фиксирует разрешённый контекст; владеет возвращённым чтением и ожидает его независимо от отрисовки изображения.</summary>
    public Task SelectAsync(WorkFolderKey key, int id)
        => SelectContextAsync(new WorkDocumentContext(key), id);

    /// <summary>Фиксирует контекст заданий или каталога; каждая страница очереди повторно проверяет его без отметки сообщений прочитанными.</summary>
    public Task SelectContextAsync(DocumentReadContext context, int id, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        folder = context; documentId = id; return LoadAsync(0, cancellationToken);
    }

    /// <summary>Обновляет видимую страницу сообщений без изменения положения страницы; признак фазы владельца уведомлений отменяет и делает недействительными запоздавшие чтения.</summary>
    public Task RefreshCurrentAsync(CancellationToken cancellationToken = default) => LoadAsync(Offset, cancellationToken);
    /// <summary>Скрывает и отменяет либо повторно загружает последний выбор при повторном открытии панели пользователем.</summary>
    public Task SetVisibleAsync(bool visible)
        => SetVisibleAsync(visible,default);
    /// <summary>Видимость фазы владельца; отменяет только пассивное чтение очереди, а не отметку прочтения или запись сообщения.</summary>
    public Task SetVisibleAsync(bool visible,CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        IsVisible = visible; return LoadAsync(0,cancellationToken);
    }
    /// <summary>Меняет страницы только при известных границах; один потребитель очереди ограничивает одновременные обращения к поставщику.</summary>
    public Task ChangePageAsync(int direction) => !IsBusy && direction == 1 && HasMore ? LoadAsync(Offset + 100)
        : !IsBusy && direction == -1 && Offset >= 100 ? LoadAsync(Offset - 100) : Task.CompletedTask;
    /// <summary>Немедленно очищает выбор при навигации архива или множественном выборе.</summary>
    public void Clear() { folder = null; documentId = 0; Cancel(); Status = "Выберите один документ."; Changed(); }
    /// <summary>Отменяет активную и ожидающую работу, делая результаты недействительными даже при игнорировании отмены зависимостью.</summary>
    public void Cancel()
    {
        revision++; active?.Cancellation.Cancel();
        while (queue.Reader.TryRead(out var pending)) { pending.Completion.TrySetResult(); pending.Cancellation.Dispose(); }
        Items = []; HasMore = false; IsBusy = false; Status = "Загрузка сообщений отменена."; Changed();
    }
    /// <summary>Делает прежнюю работу недействительной и заменяет единственное ожидающее место; скрытый или пустой контекст завершается без ввода-вывода поставщика.</summary>
    private Task LoadAsync(int offset, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Cancel(); Offset = offset;
        if (!IsVisible || folder is null) { Status = "Выберите один документ."; Changed(); return Task.CompletedTask; }
        var job = new Job(revision, folder, documentId, new(offset), CancellationTokenSource.CreateLinkedTokenSource(cancellationToken), new(TaskCreationOptions.RunContinuationsAsynchronously));
        IsBusy = true; Status = "Загрузка сообщений…";
        if (!queue.Writer.TryWrite(job)) throw new InvalidOperationException("Message queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return job.Completion.Task;
    }
    /// <summary>Последовательно владеет чтениями поставщика и ресурсами заданий в зафиксированном контексте; публиковать состояние может только текущая версия.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync())
        {
            active = job;
            try
            {
                int offsetBefore = utcOffsetHours();
                var page = await browser.LoadInContextAsync(job.Folder, job.DocumentId, job.Page, job.Cancellation.Token);
                if (job.Revision != revision || disposed || job.Cancellation.IsCancellationRequested) continue;
                // A clock-basis change during the dependency call is not enough evidence for a color comparison.
                observedOffset = offsetBefore == utcOffsetHours() ? offsetBefore : null;
                Items = page?.Items ?? []; HasMore = page?.HasMore ?? false;
                Status = page is null ? "Документ больше недоступен. Обновите архив."
                    : Items.Count == 0 ? "Нет сообщений." : $"Сообщения {Offset + 1}–{Offset + Items.Count}";
            }
            catch (OperationCanceledException) when (job.Cancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (job.Revision == revision && !disposed)
                    Status = error is TimeoutException ? "Время ожидания сообщений истекло. Повторите выбор документа."
                        : "Не удалось загрузить сообщения. Повторите выбор документа.";
            }
            finally
            {
                active = null; job.Cancellation.Dispose();
                if (job.Revision == revision) { IsBusy = false; Changed(); }
                job.Completion.TrySetResult();
            }
        }
    }
    private void Changed() { UpdateDisplayRows(); PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Принадлежит ArchiveViewModel; завершает принятую работу до освобождения диагностики окном.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        disposed = true; Cancel(); queue.Writer.TryComplete();
        if (consumer is not null) await consumer;
    }
    private sealed record Job(long Revision, DocumentReadContext Folder, int DocumentId, PageRequest Page,
        CancellationTokenSource Cancellation, TaskCompletionSource Completion);
}
