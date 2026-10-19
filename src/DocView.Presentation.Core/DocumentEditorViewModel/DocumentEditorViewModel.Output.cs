using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Observed private-file preparation state, separate from B13 persistence and dirty-draft decisions.</summary>
public sealed partial class DocumentEditorViewModel
{
    // Only opaque display evidence is borrowed; the Application session owns the actual output lease and cleanup.
    private EditingPreparedOutput? preparedOutput;
    private const string PreparedOutputStatus = "Файл подготовлен. Изменения в архиве ещё не сохранены.";

    /// <summary>Prepares one captured graph revision through the common owned command/queue; does not save to the archive.</summary>
    /// <remarks>Registered with the same cancel/drain lifetime as page/note commands. Application owns its
    /// five-minute deadline, permission checks and native worker; this ViewModel never sees a pathname or lease.</remarks>
    public AsyncUiCommand PrepareOutputCommand { get; private set; } = null!;

    /// <summary>Current borrowed file-preparation evidence, or null after a newer graph/freeze/close even before delayed projection.</summary>
    /// <remarks>Opaque metadata only; it grants no file/DB authority and cannot reset dirty or count as a
    /// committed save. A different view may advance the shared owner while this window is awaiting projection.</remarks>
    public EditingPreparedOutput? PreparedOutput
    {
        get
        {
            if (preparedOutput is not { } candidate || IsClosed || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested ||
                State?.Availability != DocumentEditingAvailability.Available || State.Graph.Revision != candidate.GraphRevision) return null;
            var published = view.Subscription.Current;
            return published.IsClosed || published.State.Availability != DocumentEditingAvailability.Available ||
                published.State.Graph.Revision != candidate.GraphRevision ? null : candidate;
        }
    }

    /// <summary>Uses the cached included index to avoid scanning every page during thumbnail/command state updates.</summary>
    private void InitializeOutputCommands() => PrepareOutputCommand = Command(_ => new PrepareEditingOutput(State!.Graph.Revision),
        _ => projection?.Included.IsEmpty == false);

    /// <summary>Records only this explicit prepare response; ordinary commands keep evidence governed by revision invalidation.</summary>
    private string? ObservePreparedOutput(EditingRequest action, EditingRequestResult result)
    {
        if (action is not PrepareEditingOutput) return null;
        preparedOutput = result.Prepared;
        if (result.Prepared is null) return null;
        return PreparedOutput is not null
            ? PreparedOutputStatus
            : "Черновик уже изменён. Подготовьте файл заново.";
    }
}
