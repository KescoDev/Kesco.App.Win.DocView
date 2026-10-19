using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Observed clean-image Stamp/DSP entry capturing readonly identity and borrowing a protected content lease.</summary>
/// <remarks>One instance belongs to each content surface. Its finite command owns the complete portable stamp
/// workflow and one extra registry lease, so readonly resource retirement cannot dispose a running action's
/// renderer. Navigation/frame changes invalidate the original target; no action retargets. The platform callback
/// supplies only interaction/composition, while Application services own permission/reservation/write/history.
/// Disposal cancels and joins interactions before the surface/preview lifetime ends.</remarks>
public sealed class DocumentStampEntryViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly PreviewViewModel preview;
    private DocumentStampTarget? captured;
    private DocumentStampWorkflowViewModel? active;
    private CancellationTokenSource? actionLifetime;
    private bool disposed;
    private Task? disposal;
    /// <summary>Creates an idle entry; opening the dialog or reading/decompressing stamps happens only on invocation.</summary>
    public DocumentStampEntryViewModel(PreviewViewModel preview, DocumentSessionRegistry sessions,
        Func<DocumentStampTarget, DocumentContentCatalog, CancellationToken, DocumentStampWorkflowViewModel> create,
        Action<int> publish, ILogger<DocumentStampEntryViewModel> logger)
    {
        this.preview = preview ?? throw new ArgumentNullException(nameof(preview));
        ArgumentNullException.ThrowIfNull(sessions); ArgumentNullException.ThrowIfNull(create); ArgumentNullException.ThrowIfNull(publish);
        BeginCommand = new(async (parameter, token) =>
        {
            var target = new DocumentStampTarget(preview.ContentContext!, preview.SelectedImage!, preview.PageIndex, preview.QuarterTurns, preview.Frame!);
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
            actionLifetime = linked; captured = target; LastReceipt = null; Status = "Проверка возможности установки штампа…"; Changed();
            try
            {
                await using var lease = await sessions.AcquireAsync(new(target.Context, target.Image.DocumentId), linked.Token);
                using var sourceLifetime = CancellationTokenSource.CreateLinkedTokenSource(linked.Token, lease.Lifetime);
                sourceLifetime.Token.ThrowIfCancellationRequested();
                if (!IsTargetCurrent(target)) { Status = "Страница изменилась. Повторите установку штампа."; return; }
                await using var workflow = create(target, lease.Content, sourceLifetime.Token);
                active = workflow; workflow.PropertyChanged += WorkflowChanged;
                void Refresh(object? sender, EventArgs args) => publish(workflow.DocumentId);
                workflow.RefreshRequested += Refresh;
                try
                {
                    await workflow.BeginCommand.ExecuteAsync(parameter);
                    LastReceipt = workflow.LastReceipt; Status = workflow.Status;
                }
                finally
                {
                    workflow.PropertyChanged -= WorkflowChanged; workflow.RefreshRequested -= Refresh;
                    active = null;
                }
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            { Status = LastReceipt is null ? "Установка штампа отменена." : "Штамп записан. Проверьте обновление документа."; }
            finally { actionLifetime = null; captured = null; Changed(); }
        }, logger, parameter => CanBegin && parameter is DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal,
            () =>
            {
                Status = LastReceipt is null ? "Установка штампа недоступна. Обновите документ и проверьте результат." :
                "Штамп записан, но завершение действия требует проверки. Обновите документ."; Changed();
            });
        BeginCommand.PropertyChanged += CommandChanged; preview.PropertyChanged += PreviewChanged;
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Shallow current-rendition availability; Application independently checks actual source and DB authority.</summary>
    public bool CanBegin => !disposed && !preview.IsBusy && !preview.IsContentBusy && !preview.IsTransitionBusy &&
        preview.ContentContext is not null && preview.SelectedImage is not null && preview.Frame?.StampView is not null && preview.QuarterTurns == 0;
    /// <summary>One owned operation; Stamp/Internal are captured kinds, never substitute employee identities.</summary>
    public AsyncUiCommand BeginCommand { get; }
    /// <summary>Safe workflow status; no captions/approval requirements/paths enter diagnostics.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Actual server receipt retained for review, even after late view changes; not a preview prediction.</summary>
    public DocumentSignatureReceipt? LastReceipt { get; private set; }
    private bool IsTargetCurrent(DocumentStampTarget target) => preview.ContentContext == target.Context && preview.SelectedImage == target.Image &&
        preview.PageIndex == target.PageIndex && preview.QuarterTurns == target.ViewQuarterTurns && ReferenceEquals(preview.Frame, target.Frame);
    private void PreviewChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (captured is { } target && !IsTargetCurrent(target)) { active?.Invalidate(); actionLifetime?.Cancel(); }
        BeginCommand.NotifyCanExecuteChanged(); Changed();
    }
    private void WorkflowChanged(object? sender, PropertyChangedEventArgs args)
    { if (active is { } workflow) { Status = workflow.Status; Changed(); } }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();
    private void Changed() { if (!disposed) PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Cancels/drains the workflow and content lease before the owner destroys transient visuals or preview resources.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        disposed = true; preview.PropertyChanged -= PreviewChanged; BeginCommand.PropertyChanged -= CommandChanged;
        await BeginCommand.DisposeAsync(); active = null; captured = null;
    }
}
