using System.Collections.Immutable;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>B-owned startup/menu integration seam; creates only passive views/models from already configured authorized ports.</summary>
public static class MailFeatureFactory
{
    /// <summary>Creates a modeless composer, transferring one exclusive delivery owner to its finite close path.</summary>
    public static MailComposeWindow CreateComposer(Window owner, int actorId, ImmutableArray<MailRecipient> senders,
        ImmutableArray<MailRecipient> contacts, OutputSelection selection, IDeliveryAttemptStore journal,
        IMailPreparation preparation, IMailTransport transport)
    {
        var delivery = new DeliveryCoordinator(journal);
        return new(new MailComposeViewModel(new(delivery, preparation, transport), actorId, senders, contacts, selection), delivery.DisposeAsync) { Owner = owner };
    }
    /// <summary>Creates lazy operator/image conversation context; does not connect a subscription or preload messages.</summary>
    public static MailHistoryWindow CreateHistory(Window owner, int actorId, int imageId, IMailConversationSource source) =>
        new(new MailHistoryViewModel(new(source, actorId), imageId)) { Owner = owner };
}
