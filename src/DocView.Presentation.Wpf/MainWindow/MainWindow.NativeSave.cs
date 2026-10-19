using DocView.Application;
using DocView.Domain;
using DocView.DataAccess;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using System.Windows;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly NativeDocumentSaveDesktop? nativeSave;
    private bool nativeSaveBusy;
    private (Guid Intent, string Path)? udcCallback;
    private readonly TextBlock nativeSaveFeedback = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    internal bool CanRunSaveFollowUps => !closing && IsLoaded;

    /// <summary>Сохраняет единственный исходный обратный вызов запуска до завершения подтверждённой инициализации рабочей области.</summary>
    internal void ConfigureUdcCallback(Guid intent, string path)
    {
        if (IsLoaded || udcCallback is not null || intent == Guid.Empty || nativeSave is null) throw new InvalidOperationException("UDC callback unavailable.");
        udcCallback = (intent, path);
    }

    /// <summary>Собственное продолжение запуска показывает частичные и неизвестные результаты без повторения исходной печати и сохранения.</summary>
    private async Task OpenUdcCallbackAsync()
    {
        if (closing || !archiveLoaded || udcCallback is not { } callback || nativeSave is null) return;
        udcCallback = null; nativeSaveBusy = true; UpdateState();
        using var correlation = DiagnosticOperationScope.Begin(logger, callback.Intent);
        try
        {
            var result = await ReturnUdcAndOpenAsync(this, callback.Intent, callback.Path, startupLifetime.Token);
            nativeSaveFeedback.Text = result.CanCheckpointNativeSource ?
                result.FollowUpIssues.IsDefaultOrEmpty ? "Результат UDC сохранён в архиве." :
                "Результат UDC сохранён в архиве, но последующее открытие не завершено. Повторять сохранение не требуется." :
                "Сохранение UDC не подтверждено. Проверьте исходное сохранение через восстановление; повторная отправка не выполнялась.";
            nativeSaveFeedback.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            logger.Log(error is DocumentSaveOperationException ? LogLevel.Warning : LogLevel.Error,
                new EventId(2434, "UdcReturnStopped"), error, "UDC return {Step} ended with {Outcome}", "Return", "Unconfirmed");
            nativeSaveFeedback.Text = "Возврат UDC не подтверждён. Проверьте профиль, исходное задание и журнал сохранения.";
            nativeSaveFeedback.Visibility = Visibility.Visible;
        }
        finally { nativeSaveBusy = false; if (!closing) UpdateState(); }
    }

    /// <summary>Исходный обратный вызов и Print Return переходят по фактическим подтверждённым идентификаторам, не заменяя квитанцию фиксации при необязательной ошибке интерфейса.</summary>
    /// <remarks>Only the native owner performs Save/recovery. Opening a document cannot authorize another print or Save dispatch.</remarks>
    internal async Task<DocumentSaveResult> ReturnUdcAndOpenAsync(Window owner, Guid intent, string? callbackPath, CancellationToken token)
    {
        var save = nativeSave ?? throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        using var correlation = DiagnosticOperationScope.Begin(logger, intent);
        var result = await save.ReturnUdcAsync(owner, intent, callbackPath, token);
        if (!result.CanCheckpointNativeSource || result.Identities is not { } identities) return result;
        DocumentSaveIssue issue;
        try { issue = await RefreshSavedNativeAsync(identities, true, token); }
        catch (Exception error)
        {
            issue = error is OperationCanceledException ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.DependencyFailed;
            logger.Log(error is OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
                new EventId(2437, "UdcSavedNavigationStopped"), error,
                "UDC follow-up {Step} ended with {Outcome}", "OpenSaved", "CommittedNavigationIncomplete");
        }
        if (issue == DocumentSaveIssue.None) return result;
        var issues = result.FollowUpIssues.IsDefault ? System.Collections.Immutable.ImmutableArray<DocumentSaveIssue>.Empty : result.FollowUpIssues;
        return result with { FollowUpIssues = issues.Add(issue) };
    }

    /// <summary>Владеет одним реальным входом под текущим зафиксированным контекстом; замкнутые ошибки не выбирают имитатор.</summary>
    private Task OpenNativeSaveAsync() => OpenNativeSaveCoreAsync(false);
    private Task OpenNativeRenditionAsync() => OpenNativeSaveCoreAsync(true);
    private Task OpenNativeRecoveryAsync() => OpenNativeSaveCoreAsync(false, recovery: true);
    private async Task OpenNativeSaveCoreAsync(bool rendition, bool recovery = false)
    {
        if (closing || nativeSaveBusy || NativeCommandIsOpen || nativeSave is null || workWindow is not null || catalogDialog is not null) return;
        nativeSaveFeedback.Text = ""; nativeSaveFeedback.Visibility = Visibility.Collapsed;
        nativeSaveBusy = true; UpdateState();
        try
        {
            if (recovery)
            {
                if (!await nativeSave.ShowRecoveryAsync(this, startupLifetime.Token))
                {
                    nativeSaveFeedback.Text = "Незавершённых сохранений текущего оператора нет.";
                    nativeSaveFeedback.Visibility = Visibility.Visible;
                }
                return;
            }
            if (rendition && workspace.Details is null) return;
            await nativeSave.ShowNewAsync(this, workspace.ReadContext, startupLifetime.Token, rendition ? workspace.Details!.DocumentId : null);
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            logger.Log(error is DocumentSaveOperationException or DatabaseFailureException ? LogLevel.Warning : LogLevel.Error,
                new EventId(2443, "NativeSaveEntryFailure"), error,
                "Native save entry {Step} ended with {Outcome}", recovery ? "OpenRecovery" : rendition ? "OpenRendition" : "OpenSave", "Refused");
            nativeSaveFeedback.Text = error is DatabaseFailureException { CommitOutcomeUnknown: true } or
                DatabaseArchiveDiscoveryCapacityException ? "Выбор архива завершился неопределённо. Возможны действия предварительной репликации." :
                error is DocumentSaveOperationException { Issue: DocumentSaveIssue.Denied } ? "Нет прав на сохранение документа." :
                "Архив сохранения недоступен. Проверьте локальность архива и доступ оператора.";
            nativeSaveFeedback.Visibility = Visibility.Visible;
        }
        finally { nativeSaveBusy = false; if (!closing) UpdateState(); }
    }

    /// <summary>Использует существующую передачу собственному окну после проверки фактических идентификаторов и прав реальной службой продолжения.</summary>
    internal async Task<DocumentSaveIssue> OpenSavedNativeAsync(DocumentSaveIdentities identities, CancellationToken token)
    {
        if (!CanRunSaveFollowUps) return DocumentSaveIssue.CapabilityUnavailable;
        await OpenDocumentAsync(new DocumentNodeContext(identities.DocumentId), identities.DocumentId, token);
        return DocumentSaveIssue.None;
    }

    internal async Task<DocumentSaveIssue> RefreshSavedNativeAsync(DocumentSaveIdentities identities, bool navigate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!CanRunSaveFollowUps) return DocumentSaveIssue.CapabilityUnavailable;
        PublishDocumentMutation(identities.DocumentId);
        if (navigate) return await OpenSavedNativeAsync(identities, token);
        return DocumentSaveIssue.None;
    }
}
