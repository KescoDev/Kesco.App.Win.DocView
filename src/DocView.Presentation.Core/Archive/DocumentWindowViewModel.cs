using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимый владелец точного происхождения чтения отдельного документа, подробностей и независимого состояния просмотра.</summary>
/// <remarks>The window supplies a borrowed Application details-read delegate, never SQL or a UI control.
/// Initial load and notification/manual refresh share one latest-operation slot. Refresh revalidates catalog
/// and details; null/revocation or failure clears old pixels. No work membership/read mark/write is created.
/// Caller owns every returned task and must drain this controller before its composition-owned session registry.</remarks>
public sealed class DocumentWindowViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Func<DocumentReadContext, int, CancellationToken, Task<DocumentDetails?>> read;
    private readonly LatestOperation loading = new();
    private readonly Func<MessageViewModel>? messageFactory;
    private MessageViewModel? messages;
    private int? displayActor;
    private int messagePosition;
    private DocumentDetails? details;
    private bool busy, closed;
    private string status = "";
    /// <summary>Зафиксированные полномочия неизменяемы всё время жизни отдельного представления.</summary>
    public DocumentReadContext Context { get; }
    /// <summary>Окно может показывать только этот документ.</summary>
    public int DocumentId { get; }
    /// <summary>Независимая область просмотра окна; общие ресурсы каталога и декодера заимствуются через аренду реестра.</summary>
    public PreviewViewModel Preview { get; }
    /// <summary>Отложенно создаваемый пассивный контроллер сообщений; возникает только по запросу исходного InfoGrid пользователем.</summary>
    public MessageViewModel? Messages => messages;
    /// <summary>Раскладка прежнего SubForm: ноль скрывает, один слева, два снизу; независима от других окон документов.</summary>
    public int MessagePosition => messagePosition;
    /// <summary>Метаданные с повторной проверкой прав либо null после ошибки или отзыва прав.</summary>
    public DocumentDetails? Details => details;
    /// <summary>Текущая собственная задача чтения или просмотра ещё выполняется.</summary>
    public bool IsBusy => busy;
    /// <summary>Только загруженная зафиксированная карточка может открыть дочерний редактор; все возможности записи по-прежнему определяет Application.</summary>
    public bool CanOpenActions => !closed && !busy && details is not null;
    /// <summary>Безопасная ошибка доступности или прав без подробностей драйвера.</summary>
    public string Status => status;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Владеет переданным новым просмотром; адаптер чтения остаётся без передачи владения.</summary>
    public DocumentWindowViewModel(DocumentReadContext context, int documentId, PreviewViewModel preview,
        Func<DocumentReadContext, int, CancellationToken, Task<DocumentDetails?>> read, Func<MessageViewModel>? messageFactory = null)
    { ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); Context = context; DocumentId = documentId; Preview = preview; this.read = read; this.messageFactory = messageFactory; Preview.PropertyChanged += PreviewDisplayChanged; }
    /// <summary>Владелец публикует уже разрешённого субъекта из собственного корня; это влияет только на отображение, не доступ к документу.</summary>
    public void SetMessageDisplayActor(int? actorId)
    {
        if (closed || displayActor == actorId) return;
        displayActor = actorId; UpdateMessageDisplay();
    }
    private void PreviewDisplayChanged(object? sender, PropertyChangedEventArgs args) { if (!closed) UpdateMessageDisplay(); }
    private void UpdateMessageDisplay() => messages?.SetDisplayContext(displayActor, Preview.ContentContext, Preview.SelectedImage);
    /// <summary>Показывает и скрывает пассивные сообщения исходными вариантами раскладки без отметок прочтения и записи документа.</summary>
    public async Task SetMessagePositionAsync(int position)
        => await SetMessagePositionAsync(position,default);
    /// <summary>Меняет только непосредственную геометрию панели независимо от более старого чтения поставщика.</summary>
    public void RequestMessagePosition(int position)
    {
        if (position is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(position)); if (closed) return;
        if (position > 0 && messages is null) messages = messageFactory?.Invoke();
        if(messagePosition != position) { messagePosition = position; Changed(); }
    }
    /// <summary>Пассивная загрузка состояния владельца; новые владельцы раскладки могут отменить устаревшее чтение без воздействия на отображение и записи.</summary>
    public async Task SetMessagePositionAsync(int position,CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();if(closed)return;
        RequestMessagePosition(position);
        if (messages is null) return;
        if (position == 0) await messages.SetVisibleAsync(false,cancellationToken);
        else
        {
            bool reopeningBound = !messages.IsVisible && messages.HasContext;
            if (!messages.IsVisible) await messages.SetVisibleAsync(true,cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (details is not null && !reopeningBound) await messages.SelectContextAsync(Context, DocumentId,cancellationToken);
        }
        cancellationToken.ThrowIfCancellationRequested();
    }
    /// <summary>Загружает или обновляет в исходной области; владелец уведомления может отменить текущее состояние.</summary>
    public Task RefreshAsync(CancellationToken token = default)
    {
        if (closed) return Task.CompletedTask;
        var previous = details;
        return loading.RunAsync(async ct =>
        {
            if (previous is null)
            {
                var current = await read(Context, DocumentId, ct); Validate(current);
                if (current is not null) await Preview.RunContentSelectionAsync(() => Preview.SelectContextAsync(Context, current, ct),
                    () => messages is not null && messagePosition > 0 ? messages.SelectContextAsync(Context, DocumentId, ct) : Task.CompletedTask,
                    () => !closed && !ct.IsCancellationRequested);
                else { Preview.Clear(); messages?.Clear(); }
                return current;
            }
            var media = Preview.RefreshContextAsync(Context, previous, ct); var header = read(Context, DocumentId, ct);
            try
            {
                await Task.WhenAll(media, header, messages is not null && messagePosition > 0 ? messages.RefreshCurrentAsync(ct) : Task.CompletedTask);
                var current = await header; Validate(current); if (current is null) { Preview.Clear(); messages?.Clear(); }
                return current;
            }
            catch { Preview.Clear(); messages?.Clear(); throw; }
        }, value => { details = value; status = value is null ? "Документ больше недоступен в исходном контексте." : ""; Changed(); },
        _ => { details = null; Preview.Clear(); messages?.Clear(); status = "Не удалось обновить документ."; Changed(); }, value => { busy = value; Changed(); }, token);
    }
    private void Validate(DocumentDetails? value) { if (value is not null && value.DocumentId != DocumentId) throw new InvalidDataException("Wrong standalone document."); }
    /// <summary>Применяет явный исходный запрос изображения и страницы к уже разрешённому окну с сохранением защиты перехода.</summary>
    public async Task ApplyLaunchSelectionAsync(int? imageId, int page, CancellationToken token)
    {
        if (closed || details is null || busy || page <= 0) throw new LegacyLaunchException("LaunchDocumentNotReady");
        await LegacyPreviewLaunchSelection.ApplyAsync(Preview, imageId, page, token);
    }
    private void Changed() { UpdateMessageDisplay(); PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Отменяет и ожидает метаданные и все запросы вида, затем освобождает только аренду декодера этого окна.</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return; closed = true; Preview.PropertyChanged -= PreviewDisplayChanged; loading.Cancel(); Preview.Clear(); messages?.Clear();
        try { await loading.DisposeAsync(); }
        finally { try { if (messages is not null) await messages.DisposeAsync(); } finally { await Preview.DisposeAsync(); } }
    }
}

