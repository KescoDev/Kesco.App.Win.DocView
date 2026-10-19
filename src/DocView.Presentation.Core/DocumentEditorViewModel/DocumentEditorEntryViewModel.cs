using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимый явный вход в редактор с фиксацией метаданных изображения для чтения перед асинхронным присоединением к рабочему столу.</summary>
/// <remarks>The composition callback owns native/window creation through the common editing host. This
/// model observes one finite command, borrows the readonly preview and never treats its pixels as editing
/// permission. Later readonly navigation cannot retarget an accepted opening. The surface owns disposal.</remarks>
public sealed class DocumentEditorEntryViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly PreviewViewModel preview;
    private readonly DocumentEditorPaneViewModel? pane;
    private bool disposed;
    /// <summary>Создаёт явную команду; черновик и источник открываются только при вызове.</summary>
    public DocumentEditorEntryViewModel(PreviewViewModel preview, Func<DocumentEditingOwnerKey, CancellationToken, Task> open, ILogger<DocumentEditorEntryViewModel> logger,
        DocumentEditorPaneViewModel? pane = null)
    {
        this.pane = pane;
        this.preview = preview ?? throw new ArgumentNullException(nameof(preview)); ArgumentNullException.ThrowIfNull(open);
        OpenCommand = new(async (_, token) =>
        {
            var capture = new DocumentEditingOwnerKey(preview.ContentContext!, preview.SelectedImage!);
            Status = "Открытие редактора…"; Changed();
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
            try { await open(capture, linked.Token); }
            finally { Status = linked.IsCancellationRequested ? "Открытие редактора отменено." : ""; Changed(); }
        }, logger, _ => CanOpen, () => { Status = "Редактор недоступен. Проверьте права, подписи и состояние исходного изображения."; Changed(); });
        preview.PropertyChanged += PreviewChanged;
        if (pane is not null) pane.PropertyChanged += PreviewChanged;
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Только доступность метаданных; фабрика Application повторно проверяет действительные права редактирования и идентичность источника.</summary>
    public bool CanOpen => !disposed && pane?.CanEnterEditor != false && !preview.IsContentBusy && !preview.IsTransitionBusy && preview.ContentContext is not null && preview.SelectedImage is not null;
    /// <summary>Наблюдаемое явное открытие; после успешного присоединения временем жизни владеют окно и сеанс.</summary>
    public AsyncUiCommand OpenCommand { get; }
    /// <summary>Безопасное сообщение открытия без путей источника, заголовка документа и сообщений исключений внешнего кода.</summary>
    public string Status { get; private set; } = "";
    private void PreviewChanged(object? sender, PropertyChangedEventArgs args) { OpenCommand.NotifyCanExecuteChanged(); Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Отменяет и ожидает ожидающий вход до освобождения заимствованного просмотра; открытые окна остаются во владении среды.</summary>
    public async ValueTask DisposeAsync() { if (disposed) return; disposed = true; preview.PropertyChanged -= PreviewChanged; if (pane is not null) pane.PropertyChanged -= PreviewChanged; await OpenCommand.DisposeAsync(); }
}
