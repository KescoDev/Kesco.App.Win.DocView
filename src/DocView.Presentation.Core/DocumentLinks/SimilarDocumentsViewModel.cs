using System.ComponentModel;
using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Явный результат исходного диалога предупреждения о дубликатах; закрытие диалога всегда отменяет попытку сохранения.</summary>
public enum SimilarDocumentChoice
{
    /// <summary>Отмена без записи черновика и изменения найденных результатов.</summary>
    Cancel,
    /// <summary>Сохранение существующего документа пользователя после обычных оставшихся подтверждений свойств.</summary>
    KeepOwn,
    /// <summary>Запрос отдельного процесса объединения для выбранного видимого кандидата; автоматического объединения нет.</summary>
    Merge
}

/// <summary>Отдельный результат диалога похожих документов; идентификатор цели допустим только для явно выбранного видимого кандидата объединения.</summary>
public sealed record SimilarDocumentDecision(SimilarDocumentChoice Choice, int? TargetDocumentId = null);

/// <summary>Переносимая граница модального взаимодействия; реализация владеет окном и закрывает его при отмене.</summary>
public interface IDocumentSimilarityInteraction
{
    /// <summary>Показывает уже загруженный исходный список предупреждения о дубликатах и возвращает конечное явное действие.</summary>
    Task<SimilarDocumentDecision> ChooseAsync(SimilarDocumentsViewModel viewModel, CancellationToken token);
}

/// <summary>Одна неизменяемая передача существующего документа на объединение; перед любым изменением необходимо повторно проверить полномочия и данные.</summary>
public sealed record DocumentPropertyMergeHandoff(DocumentPropertyReview Review, int TargetDocumentId);

/// <summary>Переносимое состояние исходного диалога SimilarDocs: ограниченные страницы, три режима совпадения, явные сохранение своего документа, объединение и отмена.</summary>
/// <remarks>Created for a frozen property review. Calls run on the presentation context, with one owned cancellable read;
/// controls disable overlapping input rather than retaining unbounded old result sets. Mode/page replacement clears
/// selection. Owner awaits disposal before releasing the dialog/service; no timer, WPF or implicit save/merge.</remarks>
public sealed class SimilarDocumentsViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly SimilarDocumentService service;
    private readonly CancellationTokenSource lifetime;
    private Task? disposal;
    private bool stopping;
    private readonly LatestOperation additionalPages = new();
    /// <summary>Загружается ограниченная фоновая порция без замены видимых кандидатов.</summary>
    public bool IsAppending { get; private set; }
    /// <summary>Зафиксированный ввод существующего документа; элементы диалога не могут изменить эту проверку.</summary>
    public DocumentPropertyReview Review { get; }
    /// <summary>Текущий исходный режим совпадения; начальный выбор определяется настройкой типа.</summary>
    public SimilarDocumentMode Mode { get; private set; } = SimilarDocumentMode.TypeDefault;
    /// <summary>Текущая отдельная область просмотра, никогда не весь набор совпадений.</summary>
    public SimilarDocumentPage? Page { get; private set; }
    /// <summary>Исходное смещение страницы с нуля.</summary>
    public int Offset { get; private set; }
    /// <summary>Видимый выбор; очищается при начале загрузки новой страницы или режима.</summary>
    public int? SelectedDocumentId { get; private set; }
    /// <summary>Состояние загрузки, ошибки или отзыва полномочий, используемое View без исследования исключений зависимостей.</summary>
    public string Status { get; private set; } = "Загрузка похожих документов…";
    /// <summary>Только успешная текущая загрузка позволяет явное решение о сохранении своего документа или объединении.</summary>
    public bool Loaded { get; private set; }
    /// <summary>Принадлежащая модели команда читает один зафиксированный режим и смещение; повторные вызовы присоединяются к её задаче.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Фиксирует одну проверку и связывает чтения со временем жизни попытки сохранения свойств владельца; ввод-вывод не выполняет.</summary>
    public SimilarDocumentsViewModel(SimilarDocumentService service, DocumentPropertyReview review,
        ILogger logger, CancellationToken ownerToken)
    {
        this.service = service; Review = review; lifetime = CancellationTokenSource.CreateLinkedTokenSource(ownerToken);
        LoadCommand = new(async (parameter, token) =>
        {
            var request = parameter as SimilarDocumentViewport ?? new(Mode, 0);
            if (!Enum.IsDefined(request.Mode) || request.Offset < 0) throw new ArgumentException("Invalid similarity viewport.");
            additionalPages.Cancel();
            Mode = request.Mode; Offset = request.Offset; Page = null; SelectedDocumentId = null; Loaded = false;
            Status = "Загрузка похожих документов…"; Changed();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            try
            {
                var page = await this.service.ReadAsync(Review, Mode, new(Offset, 100), linked.Token);
                linked.Token.ThrowIfCancellationRequested(); Page = page; Loaded = page is not null;
                Status = page is null ? "Документ или права недоступны." : page.Items.IsEmpty ? "Похожие документы не найдены." : "";
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { Status = "Поиск похожих документов отменён."; }
            catch (SimilarDocumentCapacityException error) { Status = error.Message; }
            catch (Exception) { Status = "Не удалось получить похожие документы. Повторите загрузку."; throw; }
            finally { Changed(); }
        }, logger, _ => !stopping);
    }

    /// <summary>Расширяет проверяемый список совпадений; изменённый режим делает запоздавшую порцию недействительной.</summary>
    public Task LoadMoreAsync()
    {
        if (stopping || IsAppending || LoadCommand.IsRunning || Page?.HasMore != true) return Task.CompletedTask;
        int next = checked(Offset + 100); var mode = Mode;
        return additionalPages.RunAsync(token => service.ReadAsync(Review, mode, new(next,100),token), page =>
        {
            if (page is null) { Page = null; Loaded = false; SelectedDocumentId = null; Status = "Документ или права недоступны."; }
            else { Page = page with { Items = Page!.Items.Concat(page.Items).DistinctBy(row=>row.DocumentId).ToImmutableArray() }; Offset = next; Status = ""; }
            Changed();
        }, _ => { Status = "Не удалось дочитать похожие документы. Повторите загрузку."; Changed(); },
            busy => { IsAppending = busy; Changed(); }, lifetime.Token);
    }

    /// <summary>Принимает выбор только из успешно загруженной видимой текущей страницы, а не произвольный идентификатор.</summary>
    public void Select(int? documentId)
    {
        if (stopping || LoadCommand.IsRunning || !Loaded) return;
        SelectedDocumentId = documentId is { } id && Page!.Items.Any(x => x.DocumentId == id) ? id : null; Changed();
    }
    /// <summary>Проверяет результат взаимодействия до сохранения свойств или передачи на объединение.</summary>
    public bool Accepts(SimilarDocumentDecision decision) => !stopping && !LoadCommand.IsRunning && Loaded && decision.Choice switch
    {
        SimilarDocumentChoice.Cancel or SimilarDocumentChoice.KeepOwn => decision.TargetDocumentId is null,
        SimilarDocumentChoice.Merge => decision.TargetDocumentId is { } id && SelectedDocumentId == id && Page!.Items.Any(x => x.DocumentId == id),
        _ => false
    };
    private void Changed() { if (!stopping) PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Отменяет своё единственное ожидающее чтение и дожидается команды до закрытия диалога владельцем.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync() { stopping = true; lifetime.Cancel(); await LoadCommand.DisposeAsync(); await additionalPages.DisposeAsync(); lifetime.Dispose(); PropertyChanged = null; }
}

/// <summary>Ограниченное намерение перехода страницы в параметрах команды; смена режима обычно запрашивает нулевое смещение.</summary>
public sealed record SimilarDocumentViewport(SimilarDocumentMode Mode, int Offset);
