using DocView.Domain;

namespace DocView.Application;

/// <summary>Владеет одним точным готовым результатом редактора для Email или Print независимо от полномочий Download.</summary>
/// <remarks>Reuses the existing neutral captured-graph preparer and its reservations; its historical Download name
/// does not confer Download permission or create a Download audit. The output is independently owned, with no dirty
/// checkpoint, archive save or reread of original bytes. Mutation/freeze/close of the draft invalidates later release.
/// The transport producer still must recheck its own original SQL rights/audit and drain borrows before Dispose.</remarks>
public sealed class EditorTransportOutputCapture : IAsyncDisposable
{
    private readonly EditingDownloadPreparation output;
    private readonly SemaphoreSlim gate = new(1, 1);
    private DocumentEditingSubscription? observer;
    private bool attempted, disposed;
    /// <summary>Фиксирует только неизменные происхождение, архивное исходное состояние, точную версию черновика и параметры страниц или обрезки.</summary>
    public EditorTransportOutputCapture(EditingDocumentSaveSource source, DocumentSaveSelection selection, OutputTransport transport)
    {
        if (transport is not (OutputTransport.Email or OutputTransport.Print)) throw new ArgumentException("Email or Print transport required.");
        if (selection is null || selection.RetainPageRemainder) throw new ArgumentException("Independent output selection required.");
        selection.Validate(); output = new(source, selection); Transport = transport;
    }
    /// <summary>Заданный канал выдачи из закрытого набора; не взаимозаменяем с Download.</summary>
    public OutputTransport Transport { get; }
    /// <summary>Исходные зафиксированные полномочия и версия, а не серверная фиксация и не текущее разрешение выдачи.</summary>
    public EditingDocumentSaveSource Source => output.Source;
    /// <summary>Точный постоянный набор включённых или выбранных страниц и необязательный фрагмент.</summary>
    public DocumentSaveSelection Selection => output.Selection;
    /// <summary>Точный выбранный или обрезанный граф, удерживаемый до физической подготовки; без контрольной точки и изменений.</summary>
    public DocumentEditingSnapshot? CapturedGraph { get; private set; }
    /// <summary>Потокобезопасная наблюдаемая действительность графа; каждый исполнитель сочетает её со свежими полномочиями передачи.</summary>
    public bool IsCurrent
    {
        get
        {
            var current = Volatile.Read(ref observer)?.Current;
            return !Volatile.Read(ref disposed) && current is { IsClosed: false } && current.State.Availability == DocumentEditingAvailability.Available &&
                current.State.Graph.Revision == Source.GraphRevision;
        }
    }
    /// <summary>Однократно подготавливает результат через единственного обработчика редактора; физический источник заимствуется до освобождения.</summary>
    public async Task<IEditingArtifactLease> PrepareAsync(DocumentEditingOwnerRegistry owners, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(owners);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (attempted) throw new InvalidOperationException("Transport capture already attempted.");
            attempted = true;
            observer = await owners.ObserveTransportOutputAsync(Source, token).ConfigureAwait(false);
            if (!IsCurrent) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            CapturedGraph = DocumentSaveGraphPolicy.Capture(observer.Current.State.Graph, Selection);
            var artifact = await output.PrepareAsync(owners, token).ConfigureAwait(false);
            if (!IsCurrent) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            return artifact;
        }
        finally { gate.Release(); }
    }
    /// <summary>Дожидается подготовки и сохраняет ответственность за очистку до снятия регистрации версии и освобождения результата.</summary>
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            await output.DisposeAsync().ConfigureAwait(false);
            if (observer is not null) { await observer.DisposeAsync().ConfigureAwait(false); observer = null; }
            disposed = true;
        }
        finally { gate.Release(); }
    }
    /// <summary>Исключает метаданные документа из случайного журналирования.</summary>
    public override string ToString() => nameof(EditorTransportOutputCapture);
}
