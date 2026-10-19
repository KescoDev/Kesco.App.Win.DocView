using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Lazy FaxIn/FaxOut owner with captured properties/spam/read intents, unsaved filter and late file retry.</summary>
public sealed class FaxViewModel(FaxWorkspaceService service, FaxPageRequest initial, FaxSendWorkflow? sender = null,
    Func<FaxSummary, CancellationToken, Task<DocumentSaveResult>>? save = null,
    Func<FaxSummary, CancellationToken, Task>? composeMail = null, IIncomingPreviewRenderer? renderer = null,
    FaxRecipientService? recipients = null,
    Func<int, CancellationToken, Task<FaxRecipientSelection?>>? chooseRecipient = null) : OwnedFeatureViewModel
{
    private FaxSendRequest? sendCapture;
    private bool mutationUnknown;
    /// <summary>Visible selected batch, captured independently of future list/selection changes.</summary>
    public ImmutableArray<FaxSummary> Selection { get; private set; } = [];
    /// <summary>Read-only source facts for the passive property pane.</summary>
    public IReadOnlyList<FaxPropertyDisplay> Properties => FaxPropertyDisplay.For(Selected);
    /// <summary>Only one current authorized row can enter Save review; configured provider alone is insufficient.</summary>
    public bool CanSaveSelected => !IsBusy && !mutationUnknown && save is not null && SingleSelected is { Saved: false, Rights.Read: true, Rights.Save: true };
    /// <summary>Mail opens only for one current authorized row and its independent mail right.</summary>
    public bool CanComposeSelected => !IsBusy && composeMail is not null && SingleSelected is { Rights.Read: true, Rights.MailResend: true };
    /// <summary>Original incoming property actions require one captured authorized selection.</summary>
    public bool CanMutateSelected => !IsBusy && !mutationUnknown && SingleSelected is { Direction: FaxDirection.Incoming, Rights.Read: true, Rights.EditIncoming: true };
    /// <summary>Mixed read/unread batch receives one explicit target bit; all rows must be in the same folder.</summary>
    public bool CanSetReadSelection => !IsBusy && !mutationUnknown && Selection.Length is > 0 and <= 100 &&
        Selection.All(row => row.FolderId == Request.FolderId && row.Direction == FaxDirection.Incoming && row.Rights.Read && row.Rights.EditIncoming);
    private FaxSummary? SingleSelected => Selection.Length > 1 ? null : Selected is { } row && row.FolderId == Request.FolderId && row.Direction == Request.Direction ? row : null;
    /// <summary>Send outcome is retained independently of folder refresh and property mutation receipts.</summary>
    public DeliveryReceipt? SendReceipt { get; private set; }
    /// <summary>Known refusal with completed cleanup reopens the draft; unknown/accepted actions never redial.</summary>
    public bool CanSubmitSend => !IsBusy && CanSend && sendCapture is null && SingleSelected?.Rights.Send == true &&
        (recipients is null || DirectoryRecipient?.IsValid() == true);
    /// <summary>Directory selection has its own availability; missing telephony does not disable read-only contact lookup.</summary>
    public bool CanChooseRecipient => !IsBusy && sendCapture is null && recipients is not null && chooseRecipient is not null && SingleSelected?.Rights.Read == true;
    /// <summary>Explicitly confirmed destination; native send never substitutes a free-text number.</summary>
    public FaxRecipientSelection? DirectoryRecipient { get; private set; }
    /// <summary>Queries only the original unknown fax intent, even after refresh/reselection.</summary>
    public bool CanReconcileSend => !IsBusy && sender is not null && sendCapture is not null && SendReceipt?.State == DeliveryState.Unknown;
    /// <summary>Captured folder/filter; direction is never inferred from a send receipt.</summary>
    public FaxPageRequest Request { get; set; } = initial;
    /// <summary>Current bounded fax page, including rows whose physical file arrives later.</summary>
    public FaxPage? Page { get; private set; }
    /// <summary>Local selected row; each command freezes its ID/version before awaiting.</summary>
    public FaxSummary? Selected { get; set; }
    /// <summary>One bounded lazy fax preview, independent of SQL transfer status and native full-size cache.</summary>
    public PageFrame? Preview { get; private set; }
    /// <summary>Local incoming description draft; never substituted with the active row after capture.</summary>
    public string Description { get; set; } = "";
    /// <summary>Captured fax-server destination input; simulator does not dial it.</summary>
    public string FaxNumber { get; set; } = "";
    /// <summary>Actual configured send boundary is present; this alone does not authorize a selected fax.</summary>
    public bool CanSend => sender is not null;
    /// <summary>B13 save review/consumer is supplied by composition, not a second save implementation.</summary>
    public bool CanSave => save is not null;
    /// <summary>B15 composer factory exists; invoking it opens a draft, never automatically sends mail.</summary>
    public bool CanComposeMail => composeMail is not null;
    /// <summary>Installs passive selection and description together without any server read/write.</summary>
    public void Select(FaxSummary? row)
    { if (IsBusy) return; SelectMany(row is null ? [] : [row]); }
    /// <summary>Freezes passive multi-selection only from the displayed captured folder/page.</summary>
    public void SelectMany(IReadOnlyCollection<FaxSummary> rows)
    {
        if (IsBusy || rows.Count > 100 || rows.Any(row => row is null || row.FolderId != Request.FolderId || row.Direction != Request.Direction ||
            !row.Rights.Read || Page is not null && !Page.Items.Contains(row)) || rows.Select(row => row.Id).Distinct().Count() != rows.Count) return;
        Selection = [.. rows]; Selected = Selection.Length == 1 ? Selection[0] : null;
        Preview = null; DirectoryRecipient = null; Description = Selected?.Description ?? ""; Changed();
    }
    /// <summary>Loads the captured incoming/outgoing/unsaved page and clears stale selection.</summary>
    public Task RefreshAsync()
    {
        var request = Request;
        return RunAsync(token => LoadAsync(request, token));
    }
    private async Task LoadAsync(FaxPageRequest request, CancellationToken token)
    {
        Selected = null; Selection = []; Preview = null; Page = null; DirectoryRecipient = null;
        var page = await service.ListAsync(request, token); token.ThrowIfCancellationRequested();
        if (Request != request) return;
        Page = page;
        if (!mutationUnknown) { Receipt = null; Status = "Факсы: " + page.Items.Length + "."; }
    }
    /// <summary>Sets a captured incoming property, never repeats a write from UDP/list refresh notifications.</summary>
    public Task MutateAsync(FaxMutationKind kind, bool value = false)
    {
        if (!CanMutateSelected || Selected is not { } row) return Task.CompletedTask;
        var request = new FaxMutation(Guid.NewGuid(), Request.ActorId, row.Id, row.Version, kind, Description, value);
        var folder = Request;
        return RunAsync(async token => await ObserveMutationAsync(await service.MutateAsync(request, token), folder, token));
    }
    /// <summary>One captured original read/unread batch; no current selection is consulted after awaiting.</summary>
    public Task SetReadSelectionAsync(bool value)
    {
        if (!CanSetReadSelection) return Task.CompletedTask;
        var folder = Request;
        var batch = new FaxReadBatch(Guid.NewGuid(), folder.ActorId, folder.FolderId, [.. Selection.Select(row => new FaxReadTarget(row.Id, row.Version))], value);
        return RunAsync(async token => await ObserveMutationAsync(await service.SetReadBatchAsync(batch, token), folder, token));
    }
    private async Task ObserveMutationAsync(DeliveryReceipt result, FaxPageRequest folder, CancellationToken token)
    {
        mutationUnknown |= result.State == DeliveryState.Unknown || result.Issue == DeliveryIssue.CleanupFailed;
        Display(result, "Изменение факса подтверждено.");
        if (result.State == DeliveryState.Accepted && Request == folder)
        {
            await LoadAsync(folder, token); Receipt = result; Status = "Изменение факса подтверждено.";
        }
    }
    /// <summary>Captures one fax-server action; unknown outcome allows only status lookup, not another call.</summary>
    public Task SendAsync()
    {
        if (!CanSubmitSend || sender is null || Selected is not { } row) return Task.CompletedTask;
        var recipient = DirectoryRecipient;
        sendCapture = new(Guid.NewGuid(), Request.ActorId, row.Id, row.Version, recipient?.Contact.Name ?? row.Recipient,
            recipient?.DialNumber ?? FaxNumber, Description) { DirectoryRecipient = recipient };
        var capture = sendCapture;
        return RunAsync(async token =>
        {
            var result = await sender.SubmitAsync(capture, token);
            if (result.State == DeliveryState.NotStarted && result.Issue != DeliveryIssue.CleanupFailed) sendCapture = null;
            ShowSend(result);
        });
    }
    /// <summary>Owned chooser returns an immutable destination for the captured fax/actor; cancel has no sender effects.</summary>
    public Task ChooseRecipientAsync()
    {
        if (!CanChooseRecipient || chooseRecipient is null || Selected is not { } row) return Task.CompletedTask;
        var folder = Request; DirectoryRecipient = null;
        return RunAsync(async token =>
        {
            var choice = await chooseRecipient(folder.ActorId, token);
            token.ThrowIfCancellationRequested();
            if (choice is null || choice.ActorId != folder.ActorId || !choice.IsValid() || Request != folder || Selected != row) return;
            DirectoryRecipient = choice; FaxNumber = choice.DialNumber; Status = "Получатель факса подтверждён.";
        });
    }
    /// <summary>Explicit reconciliation of the original fax-server action, never another call.</summary>
    public Task ReconcileSendAsync() => !CanReconcileSend || sender is null || sendCapture is null ? Task.CompletedTask : RunAsync(async token =>
        ShowSend(await sender.ReconcileAsync(sendCapture.IntentId, sendCapture.ActorId, token)));
    private void ShowSend(DeliveryReceipt value)
    { SendReceipt = value; Display(value, "Факсовый сервер принял задание."); }
    /// <summary>Delegates captured SaveFax to B13's supplied review/use-case chain; only actual complete identities are shown.</summary>
    public Task SaveAsync()
    {
        if (!CanSaveSelected || save is null || Selected is not { } row) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            var result = await save(row, token);
            Status = result.CanCheckpointNativeSource ? "Факс сохранён в архиве." : result.IsComplete ? "Сохранение в симуляторе подтверждено." : "Сохранение не подтверждено. Исходный факс сохранён.";
        });
    }
    /// <summary>Opens B15 compose for the captured fax; no direct send and no early MarkResend.</summary>
    public Task ComposeMailAsync()
    {
        if (!CanComposeSelected || composeMail is null || Selected is not { } row) return Task.CompletedTask;
        return RunAsync(token => composeMail(row, token));
    }
    /// <summary>Tries a late physical file once; source is released independently without modifying status/association.</summary>
    public Task LocateAsync()
    {
        if (Selected is not { } row) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            await using var source = await service.OpenAsync(Request.ActorId, row.Id, row.Version, token);
            Preview = null;
            if (source is not null && renderer is not null)
            {
                var frame = await renderer.RenderAsync(source, 0, token); FeaturePreviewRules.Validate(frame); token.ThrowIfCancellationRequested(); Preview = frame;
            }
            Status = source is null ? "Файл факса ещё недоступен. Обновите позднее." : "Файл факса доступен.";
        });
    }
    /// <summary>Drains owned work and drops the single displayed frame before closing.</summary>
    public override async ValueTask DisposeAsync() { await base.DisposeAsync(); Preview = null; }
}
