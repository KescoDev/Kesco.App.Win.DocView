using System.ComponentModel;
using System.Threading.Channels;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Отложенное владение панелью подписей одного независимого окна просмотра с ограниченной заменой точных контекстов содержимого.</summary>
/// <remarks>Preview events produce one latest pending target; a single consumer drains the old command owner before
/// constructing/loading another. Expanded/visible state activates reads; zoom/page/scroll do not reload signatures.
/// Content refresh/revocation clears the old target. Closing cancels/drains the accepted owners and queue, without
/// timers, WPF or unobserved tasks. All state and factory calls occur on the owning presentation context.</remarks>
public sealed class DocumentSignaturePanelViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private sealed record Target(DocumentSignatureScope Scope, int EmployeeId);
    private readonly PreviewViewModel preview;
    private readonly Func<int?> workspaceEmployee;
    private readonly Func<DocumentSignatureScope, int, DocumentSignaturesViewModel> factory;
    private readonly ILogger logger;
    private readonly Action<int>? refresh;
    private readonly Action<DocumentSignatureScope>? refreshOverlay;
    private readonly Channel<bool> queue = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });
    private Target? desired, installed;
    private Task? consumer, disposal, activeDrain;
    private bool visible, closing, reloadPending;
    /// <summary>Один владелец команд точного содержимого; null при скрытой панели, загрузке замены и недоступности.</summary>
    public DocumentSignaturesViewModel? Active { get; private set; }
    /// <summary>Безопасное состояние панели; состояния отдельных операций остаются в Active.</summary>
    public string Status { get; private set; } = "Раскройте панель подписей.";
    public string DisplayStatus => Status.Length > 0 ? Status : Active?.Status ?? "";
    public AsyncUiCommand OpenEmployeeCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Фиксирует независимые состояния фабрики и предпросмотра, но не читает подписи до явного показа.</summary>
    public DocumentSignaturePanelViewModel(PreviewViewModel preview, Func<int?> workspaceEmployee,
        Func<DocumentSignatureScope, int, DocumentSignaturesViewModel> factory, ILogger<DocumentSignaturePanelViewModel> logger,
        Action<int>? refresh = null, Func<int, CancellationToken, Task>? openEmployee = null,
        Action<DocumentSignatureScope>? refreshOverlay = null)
    {
        this.preview = preview; this.workspaceEmployee = workspaceEmployee; this.factory = factory; this.logger = logger; this.refresh = refresh;
        this.refreshOverlay = refreshOverlay;
        OpenEmployeeCommand = new(async (value, token) => { Status = ""; Changed(); await openEmployee!((int)value!, token); }, logger,
            value => !closing && openEmployee is not null && value is int id && id > 0 && Active?.Snapshot?.Rows.Any(row => row.ActorId == id || row.EmployeeForId == id) == true,
            () => { Status = "Не удалось открыть карточку сотрудника."; Changed(); });
        preview.PropertyChanged += PreviewChanged;
    }
    /// <summary>Ввод видимости интерфейса; скрытие отклоняет старые контексты и ожидает их собственные операции.</summary>
    public void SetVisible(bool value) { if (!closing) { visible = value; Capture(); } }
    private void PreviewChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(preview.OverlayRevision))
        { reloadPending = true; queue.Writer.TryWrite(true); consumer ??= ConsumeAsync(); return; }
        if (args.PropertyName is null or nameof(preview.ContentContext) or nameof(preview.ContentDocumentId) or
            nameof(preview.SelectedVariant) or nameof(preview.IsContentBusy) or nameof(preview.IsTransitionBusy)) Capture();
    }
    private void Capture()
    {
        if (closing) return;
        Target? target = null;
        if (visible && !preview.IsContentBusy && !preview.IsTransitionBusy && preview.ContentContext is { } context &&
            preview.ContentDocumentId > 0 && preview.SelectedVariant is { } key)
        {
            int? employee = context is WorkDocumentContext work ? work.Folder.EmployeeId : workspaceEmployee();
            if (employee is > 0)
                target = new(new(context, preview.ContentDocumentId, key.Kind == ContentVariantKind.Image ? key.Value : null), employee.Value);
        }
        if (target == desired && (consumer is not null || target is null))
        { if (target is null && Active is null) { Status = visible ? "Выберите сохранённый вариант документа." : "Раскройте панель подписей."; Changed(); } return; }
        desired = target;
        // Немедленно отзываем прежние видимые строки и отменяем их чтение и запись с владельцем; потребитель наблюдает одно это завершение.
        if (installed != target && Active is { } obsolete)
        { Active = null; activeDrain = DrainAsync(obsolete); Changed(); }
        queue.Writer.TryWrite(true); consumer ??= ConsumeAsync();
    }
    private async Task ConsumeAsync()
    {
        await foreach (var _ in queue.Reader.ReadAllAsync())
        {
            while (!closing && installed != desired)
            {
                var old = Active; Active = null; installed = null; Changed();
                if (activeDrain is { } drain) { await drain; activeDrain = null; }
                if (old is not null) await DrainAsync(old);
                if (closing) break;
                var target = desired;
                if (target is null) { Status = visible ? "Выберите сохранённый вариант документа." : "Раскройте панель подписей."; Changed(); break; }
                try
                {
                    var next = factory(target.Scope, target.EmployeeId); next.RefreshRequested += MutationCompleted; next.PropertyChanged += ActiveChanged; Active = next; installed = target;
                    Status = ""; Changed(); await next.LoadCommand.ExecuteAsync();
                }
                catch (Exception error)
                {
                    if (Active is { } failed) await DrainAsync(failed);
                    Active = null; installed = target;
                    Status = "Не удалось загрузить подписи."; Warn("Signature panel replacement failed", error); Changed();
                }
            }
            if (!closing && reloadPending && installed == desired && Active is { IsBusy: false } current)
            { reloadPending = false; await current.LoadCommand.ExecuteAsync(); }
        }
    }
    private async Task DrainAsync(DocumentSignaturesViewModel owner)
    {
        try { await owner.DisposeAsync(); }
        catch (Exception error) { Warn("Signature panel owner drain failed", error); }
        finally { owner.RefreshRequested -= MutationCompleted; owner.PropertyChanged -= ActiveChanged; }
    }
    private void ActiveChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (reloadPending && Active is { IsBusy: false }) queue.Writer.TryWrite(true);
        OpenEmployeeCommand.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(nameof(DisplayStatus)));
    }
    private void MutationCompleted(object? sender, EventArgs args)
    {
        if (closing || sender is not DocumentSignaturesViewModel current) return;
        // Сигнал входит в уже принадлежащую корню очередь уведомлений; этот обратный вызов не выполняет ввод-вывод обновления.
        try
        {
            if (args is SignatureRefreshEventArgs57 { Committed: true, Scope.ImageId: not null } change && refreshOverlay is not null)
                refreshOverlay(change.Scope);
            else refresh?.Invoke(current.Scope.DocumentId);
        }
        catch (Exception error) { Warn("Signature panel refresh signal failed", error); }
    }
    private void Warn(string operation, Exception error)
    { try { logger.LogWarning("{Operation}: {ExceptionType}", operation, error.GetType().Name); } catch { } }
    private void Changed()
    {
        if (closing) return;
        OpenEmployeeCommand.NotifyCanExecuteChanged();
        try { PropertyChanged?.Invoke(this, new(null)); }
        catch (Exception error) { try { logger.LogWarning("Signature panel notification failed: {ExceptionType}", error.GetType().Name); } catch { } }
    }
    /// <summary>Отсоединяет ввод предпросмотра, отменяет активного владельца команд и ожидает обработчик до освобождения ресурсов.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        closing = true; preview.PropertyChanged -= PreviewChanged; desired = null; queue.Writer.TryComplete();
        await OpenEmployeeCommand.DisposeAsync();
        if (Active is { } active) await DrainAsync(active);
        if (activeDrain is { } drain) await drain;
        if (consumer is not null) await consumer; Active = null; installed = null; PropertyChanged = null;
    }
}
