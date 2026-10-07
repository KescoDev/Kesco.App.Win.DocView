using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Lazy incoming-folder list and immutable multi-selection/import owner with a captured target.</summary>
public sealed class AcquisitionViewModel(IIncomingFileSource source, AcquisitionWorkflow workflow, int actorId,
    AcquisitionMode mode, AcquisitionTarget? target, IIncomingPreviewRenderer? renderer = null) : OwnedFeatureViewModel
{
    /// <summary>Current bounded page; preview/import never enumerate the whole directory on the UI thread.</summary>
    public IncomingFilePage? Page { get; private set; }
    /// <summary>Explicit current-page multi-selection; selected file versions remain captured across await.</summary>
    public ImmutableArray<IncomingFile> Selected { get; set; } = [];
    /// <summary>Current bounded preview frame, loaded only after exact source readiness and released on selection refresh.</summary>
    public PageFrame? Preview { get; private set; }
    /// <summary>Refreshes a page, clearing stale selection; notification handlers coalesce a refresh without auto-import.</summary>
    public Task RefreshAsync(string? continuation = null) => RunAsync(async token =>
    {
        var page = await source.ListAsync(continuation, token); token.ThrowIfCancellationRequested();
        Page = page; Selected = []; Preview = null; Status = "Файлы: " + page.Items.Length + ".";
    });
    /// <summary>Previews one captured file through the existing isolated renderer port, never opens a UI path.</summary>
    public Task PreviewAsync()
    {
        if (Selected.Length != 1 || renderer is null) return Task.CompletedTask;
        var file = Selected[0];
        return RunAsync(async token =>
        {
            IIncomingFileRead? held = null;
            for (int probe = 0; ; probe++)
            {
                try { held = await source.OpenReadyAsync(file, token); break; }
                catch (DeliveryRefusalException refusal) when (refusal.Issue == DeliveryIssue.Busy && probe < 11)
                { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, 100 * (probe + 1))), token); }
            }
            await using (held)
            {
                var frame = await renderer.RenderAsync(held, 0, token); FeaturePreviewRules.Validate(frame);
                token.ThrowIfCancellationRequested(); Preview = frame; Status = "Предпросмотр подготовлен.";
            }
        });
    }
    /// <summary>Imports the exact selected versions and target through the actual supplied save consumer.</summary>
    public Task ImportAsync()
    {
        var request = new AcquisitionRequest(Guid.NewGuid(), actorId, mode, target, Selected);
        return RunAsync(async token => Display(await workflow.ImportAsync(request, token), "Приём файлов подтверждён владельцем сохранения."));
    }
    /// <summary>Drains current import and stops this owner's watcher/metadata source; original files remain intact.</summary>
    public override async ValueTask DisposeAsync() { await base.DisposeAsync(); Preview = null; await source.DisposeAsync(); }
}
