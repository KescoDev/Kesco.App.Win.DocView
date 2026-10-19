using System.Collections.Immutable;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Граница подключения запуска и меню, создающая только пассивные представления и модели уже настроенных разрешённых интерфейсов.</summary>
public static class MailFeatureFactory
{
    /// <summary>Создаёт немодальный редактор сообщения, передавая исключительного владельца доставки его ограниченному закрытию.</summary>
    public static MailComposeWindow CreateComposer(Window owner, int actorId, ImmutableArray<MailRecipient> senders,
        ImmutableArray<MailRecipient> contacts, OutputSelection selection, IDeliveryAttemptStore journal,
        IMailPreparation preparation, IMailTransport transport, MailResponseContext? response = null,
        Func<ValueTask>? releasePreparation = null)
    {
        var delivery = new DeliveryCoordinator(journal);
        return new(new MailComposeViewModel(new(delivery, preparation, transport), actorId, senders, contacts, selection, response),
            async () => { await delivery.DisposeAsync(); if (releasePreparation is not null) await releasePreparation(); })
        { Owner = owner };
    }
    /// <summary>Создаёт отложенный контекст бесед оператора и изображения без подключения подписки и предварительной загрузки сообщений.</summary>
    public static MailHistoryWindow CreateHistory(Window owner, int actorId, int imageId, IMailConversationSource source,
        Func<MailResponseContext, CancellationToken, Task>? respond = null, Func<ValueTask>? releaseSource = null) =>
        new(new MailHistoryViewModel(new(source, actorId), imageId, new DocView.Infrastructure.LocalMailAttachmentPublisher(), respond), releaseSource) { Owner = owner };
}
