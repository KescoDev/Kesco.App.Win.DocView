using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Контекст Mails с загрузкой по требованию для зафиксированных оператора и изображения; владеет одним конечным сеансом подписки.</summary>
public sealed class MailHistoryViewModel : OwnedFeatureViewModel
{
    private readonly MailConversationSession session;
    private readonly int imageId;
    private readonly IMailAttachmentPublisher? publisher;
    private readonly Func<MailResponseContext, CancellationToken, Task>? respond;
    private readonly SynchronizationContext? context;
    private MailConversation? selected;
    private bool closed;
    private int invalidationPosted;
    /// <summary>Фиксирует диспетчер представления; сеанс владеет сетевой работой, этот владелец только публикует состояние просмотра.</summary>
    public MailHistoryViewModel(MailConversationSession session, int imageId, IMailAttachmentPublisher? publisher = null,
        Func<MailResponseContext, CancellationToken, Task>? respond = null)
    {
        this.session = session; this.imageId = imageId; context = SynchronizationContext.Current;
        this.publisher = publisher;
        this.respond = respond;
        session.Invalidated += Invalidate;
    }
    /// <summary>Изменения подписки требуют явной ограниченной повторной загрузки вместо фонового получения всего почтового ящика.</summary>
    public bool IsStale { get; private set; }
    /// <summary>Текущая страница переписки; создание представления не получает историю или вложения сообщений.</summary>
    public MailConversationPage? Page { get; private set; }
    /// <summary>Зафиксированный выбор сводки, независимый от последующих обновлений списка.</summary>
    public MailConversation? Selected
    {
        get => selected;
        set { if (selected == value) return; selected = value; Cancel(); Message = null; Changed(); }
    }
    /// <summary>Одно сообщение, загружаемое по требованию; содержимое вложений остаётся незапрошенным.</summary>
    public MailMessage? Message { get; private set; }
    /// <summary>Настроенный владелец может создать разрешённый составитель ответа; это никогда не отправляет ответ автоматически.</summary>
    public bool CanRespond => respond is not null && !IsBusy && Selected is not null;
    /// <summary>Повторно проверяет текущую принадлежность и метаданные содержимого и фиксирует исходный источник ответа собственного механизма до открытия составителя.</summary>
    public Task RespondAsync(bool forward)
    {
        var capture = Selected;
        if (respond is null || capture is null || Page?.Items.Contains(capture) != true) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            var message = await session.ReadMessageAsync(imageId, capture, token);
            token.ThrowIfCancellationRequested();
            if (Selected != capture || message.ChangeKey is null) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            if (!forward && message.ReplyTo.IsDefault) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            var replyTo = message.ReplyTo.IsDefault ? System.Collections.Immutable.ImmutableArray<MailRecipient>.Empty : message.ReplyTo;
            if (!forward && replyTo.IsEmpty && message.Sender is null) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            var context = new MailResponseContext(imageId, capture, message.ChangeKey, forward, message.Attachments, message.Sender, replyTo);
            if (!context.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            await respond(context, token);
        });
    }
    /// <summary>Явная загрузка по требованию, включая непрозрачное продолжение; без предварительной загрузки всего ящика.</summary>
    public Task LoadAsync(string? continuation = null) => RunAsync(async token =>
    { var page = await session.ReadAsync(imageId, continuation, token); token.ThrowIfCancellationRequested(); selected = null; Message = null; Page = page; IsStale = false; Status = "Переписка: " + page.Items.Length + "."; });
    /// <summary>Загружает только выбранное зафиксированное сообщение и проверяет происхождение выбора из текущей разрешённой страницы.</summary>
    public Task OpenAsync()
    {
        var selected = Selected;
        if (selected is null || Page?.Items.Contains(selected) != true) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            var message = await session.ReadMessageAsync(imageId, selected, token); token.ThrowIfCancellationRequested();
            if (Selected != selected) return; Message = message; Status = "Письмо загружено.";
        });
    }
    /// <summary>Явное переподключение подписки с завершением прежнего владельца вместо добавления ещё одного соединения.</summary>
    public Task ReconnectAsync() => RunAsync(async token => { await session.ReconnectAsync(token); Status = "Обновление переписки подключено."; });
    /// <summary>Сохраняет только выбранное вложение сообщения; издатель владеет закрытой подготовкой и публикацией без перезаписи.</summary>
    public Task SaveAttachmentAsync(string attachmentId, string destination)
    {
        var capture = Selected;
        if (publisher is null || capture is null || Message?.Attachments.Any(x => x.Id == attachmentId) != true)
            return Task.CompletedTask;
        return RunAsync(async token =>
        {
            await publisher.PublishAsync(destination,
                (stream, cancellation) => session.CopyAttachmentAsync(imageId, capture, attachmentId, stream, cancellation), token);
            Status = "Вложение сохранено.";
        });
    }
    /// <summary>Дожидается ожидающего ввода-вывода истории, затем закрывает владельца подписки и обратных вызовов.</summary>
    public override async ValueTask DisposeAsync()
    { closed = true; session.Invalidated -= Invalidate; await base.DisposeAsync(); await session.DisposeAsync(); }

    private void Invalidate()
    {
        if (Interlocked.Exchange(ref invalidationPosted, 1) != 0) return;
        void Publish(object? unused)
        {
            Interlocked.Exchange(ref invalidationPosted, 0);
            if (closed) return;
            IsStale = true;
            Status = session.SubscriptionIssue == DeliveryIssue.None ? "Переписка изменилась. Обновите список." : "Подписка прервана. Повторите подключение.";
            Changed();
        }
        if (context is null) Publish(null); else context.Post(Publish, null);
    }
}
