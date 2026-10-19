using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Наблюдаемое состояние подготовки закрытого файла, отдельное от сохранения и решений о несохранённом черновике.</summary>
public sealed partial class DocumentEditorViewModel
{
    // Only opaque display evidence is borrowed; the Application session owns the actual output lease and cleanup.
    private EditingPreparedOutput? preparedOutput;
    private const string PreparedOutputStatus = "Файл подготовлен. Изменения в архиве ещё не сохранены.";

    /// <summary>Подготавливает одну зафиксированную версию графа через общие команду и очередь с владельцем; не сохраняет в архив.</summary>
    /// <remarks>Registered with the same cancel/drain lifetime as page/note commands. Application owns its
    /// five-minute deadline, permission checks and native worker; this ViewModel never sees a pathname or lease.</remarks>
    public AsyncUiCommand PrepareOutputCommand { get; private set; } = null!;

    /// <summary>Текущее заимствованное доказательство подготовки файла или null после нового графа, блокировки или закрытия ещё до отложенного проецирования.</summary>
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

    /// <summary>Использует кэшированный индекс включённых страниц, избегая обхода всех страниц при обновлении состояния миниатюр и команд.</summary>
    private void InitializeOutputCommands() => PrepareOutputCommand = Command(_ => new PrepareEditingOutput(State!.Graph.Revision),
        _ => projection?.Included.IsEmpty == false);

    /// <summary>Записывает только этот явный ответ подготовки; у обычных команд доказательства подчиняются недействительности версии.</summary>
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
