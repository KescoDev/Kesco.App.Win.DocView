using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly Func<CapturedMessageDocumentSelection, MessageSendViewModel>? contextSendFactory;
    private readonly MessageDocumentSelectionController? messageSelectionAuthority;
    private bool messageSelectionPreparing;
    private Task messagePreparationTask = Task.CompletedTask;

    /// <summary>Фиксирует реальный источник БД до возможной замены строк отметками прочтения перед составлением сообщения.</summary>
    private async Task OpenContextSendAsync()
    {
        if (!CanOpenSend || OwnEmployeeId is not { } actor) return;
        messageSelectionPreparing = true; UpdateState();
        try
        {
            if (!await workspace.PrepareNavigationAsync() || closing || workWindow is not null ||
                workspace.ReadContext is not { } origin) return;
            var ids = workspace.CaptureMessageSelection();
            if (ids.Length is 0 or > 100) return;
            var capture = new CapturedMessageDocumentSelection(origin, actor, ids,
                workspace.IsWork && model.SelectedFolder?.CanManageWork == true);
            var workRows = CapturedDocuments(); var unread = workspace.HasUnreadMessageSelection;
            if (!await messageSelectionAuthority!.AuthorizeAsync(capture, startupLifetime.Token)) return;
            if (closing || workspace.ReadContext != origin || OwnEmployeeId != actor) return;
            ArchiveSendContext? workContext = null;
            if (origin is WorkDocumentContext work)
                workContext = await interactions.PrepareCapturedSendAsync(work.Folder, workRows);
            else if (unread && model.ReadMarks is { } marks)
                await marks.MarkCapturedIdsAsync(capture.DocumentIds);
            startupLifetime.Token.ThrowIfCancellationRequested();
            if (closing || workWindow is not null || workspace.ReadContext != origin || OwnEmployeeId != actor) return;
            var operation = contextSendFactory!(capture);
            operation.ConfigurePersonalMessages(display.Current.Layout.PersonMessage);
            var window = new MessageSendWindow(operation, CreateConfiguredMailingList) { Owner = this };
            workViewModel = operation; workWindow = window;
            window.Closed += async (_, _) =>
            {
                await operation.DisposeAsync();
                if (ReferenceEquals(workWindow, window)) { workWindow = null; workViewModel = null; }
                if (!closing) await RunAsync(async () =>
                {
                    if (workContext is not null)
                    {
                        await interactions.CompleteSendAsync(workContext, operation); workspace.ReconcileSelection();
                        if (workspace.IsWork && model.SelectedFolder?.Key == workContext.Source && workContext.Documents.Count == 1)
                            workspace.AdoptCurrentDocument();
                    }
                    else if (operation.RequiresOwnerRefresh)
                        foreach (int id in capture.DocumentIds) PublishDocumentMutation(id);
                });
                UpdateState();
            };
            window.Show();
        }
        finally { messageSelectionPreparing = false; if (!closing) UpdateState(); }
    }

    /// <summary>Запрашивающее дочернее окно владеет редактором сообщения и его фактическим закрытием, а не место основного рабочего диалога.</summary>
    internal async Task<MessageSendWindow> CreateCapturedComposerAsync(DocumentReadContext origin, IReadOnlyList<int> ids,
        Window owner, CancellationToken token, ComposeMessageLaunch? launch = null)
    {
        Dispatcher.VerifyAccess();
        if (closing || contextSendFactory is null || messageSelectionAuthority is null || mailingFactory is null || OwnEmployeeId is not { } actor)
            throw new LegacyLaunchException("LaunchMessageConsumerUnavailable");
        var capture = new CapturedMessageDocumentSelection(origin, actor, ids);
        if (!await messageSelectionAuthority.AuthorizeAsync(capture, token)) throw new LegacyLaunchException("LaunchMessageSourceUnavailable");
        token.ThrowIfCancellationRequested();
        if (closing || OwnEmployeeId != actor) throw new LegacyLaunchException("LaunchMessageActorChanged");
        var operation = contextSendFactory(capture);
        operation.ConfigurePersonalMessages(display.Current.Layout.PersonMessage);
        if (launch is not null) operation.ConfigureLaunchDraft(launch);
        return new(operation, CreateConfiguredMailingList) { Owner = owner };
    }
}
