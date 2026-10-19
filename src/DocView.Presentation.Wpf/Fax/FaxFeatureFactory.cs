using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Граница FaxIn/FaxOut с фактическими интерфейсами исполнителя и папки, вызовом проверки сохранения и составления сообщения.</summary>
public static class FaxFeatureFactory
{
    /// <summary>Создаёт собственное представление факсов; недоступные возможности сохранения, почты и сервера явно отключены.</summary>
    public static FaxWindow Create(Window owner, FaxPageRequest request, IDeliveryAttemptStore journal,
        IFaxWorkspaceStore store, IFaxFileLocator files, IFaxSendPreparation? preparation = null, IFaxSender? sender = null,
        Func<FaxSummary, CancellationToken, Task<DocumentSaveResult>>? save = null,
        Func<FaxSummary, CancellationToken, Task>? composeMail = null, IIncomingPreviewRenderer? renderer = null, IExternalListProfileStore? profiles = null,
        FaxRecipientService? recipients = null, string? language = null)
    {
        var delivery = new DeliveryCoordinator(journal);
        var send = preparation is not null && sender is not null ? new FaxSendWorkflow(delivery, preparation, sender, recipients) : null;
        FaxWindow? window = null;
        window = new(new FaxViewModel(new(store, files, delivery), request, send, save, composeMail, renderer, recipients,
            recipients is null ? null : (actor, token) => FaxRecipientWindow.ChooseAsync(window!, recipients, actor, token, language)),
            delivery.DisposeAsync, profiles) { Owner = owner };
        return window;
    }
}
