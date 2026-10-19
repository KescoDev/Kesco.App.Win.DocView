using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Переносимый вывод локальных изображений в папку с явными командами проверки, отправки и согласования.</summary>
/// <remarks>One command owns work at a time. Ordered receipts survive cancellation and cleanup failures.
/// No command retries publication, settings persistence or archive audit. The interaction owns all technical
/// dependencies and is retained after a failed close. Row edits only affect a later immutable capture.</remarks>
public sealed class LocalImageDiskOutputViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly ILocalImageDiskOutput output;
    private readonly ILocalImageDiskOutputInteraction interaction;
    private readonly AsyncUiCommand[] commands;
    private CancellationTokenSource? active;
    private bool busy, cleanup, closing;
    private string reason = "", destination = "", status = "Добавьте изображения, укажите параметры и причину сохранения.";
    private bool confirmed;
    private LocalImageOutputRow? selectedRow;
    private int originalReceiptCount;
    /// <summary>Создаёт модель только метаданных; платформенные владельцы создаются по требованию явной команды.</summary>
    public LocalImageDiskOutputViewModel(ILocalImageDiskOutput output, ILocalImageDiskOutputInteraction interaction, ILogger logger)
    {
        this.output = output; this.interaction = interaction;
        Add = Command(AddAsync, () => !cleanup && Items.Count < 16);
        Review = Command(ReviewAsync, () => !cleanup && Items.Count > 0);
        Save = Command(SaveAsync, () => !cleanup && Items.Count > 0 && confirmed && !string.IsNullOrWhiteSpace(destination));
        Recover = Command(RecoverAsync, () => cleanup);
        MoveUp = Command(_ => MoveAsync(-1), () => !cleanup && SelectedRow is not null && Items.IndexOf(SelectedRow) > 0);
        MoveDown = Command(_ => MoveAsync(1), () => !cleanup && SelectedRow is not null && Items.IndexOf(SelectedRow) < Items.Count - 1);
        Cancel = new((_, _) => { active?.Cancel(); return Task.CompletedTask; }, logger, _ => busy);
        commands = [Add, Review, Save, Recover, MoveUp, MoveDown, Cancel];
        AsyncUiCommand Command(Func<CancellationToken, Task> action, Func<bool> allowed) =>
            new((_, token) => RunAsync(action, token), logger, _ => !busy && !closing && allowed(),
                () => { status = "Действие не завершено. Проверьте результаты; повторная отправка не выполнялась."; Changed(); });
    }
    /// <summary>Ограниченный явный порядок источников; неотмеченные элементы остаются видимыми.</summary>
    public ObservableCollection<LocalImageOutputRow> Items { get; } = [];
    /// <summary>Исходные последствия для каждого элемента и отдельно добавленные наблюдения согласования.</summary>
    public ObservableCollection<string> Receipts { get; } = [];
    /// <summary>Исходная причина, сохраняемая до проверки Domain.</summary>
    public string Reason { get => reason; set { reason = value; Changed(); } }
    /// <summary>Введённое пользователем назначение для технической проверки; не признак разрешённого пути.</summary>
    public string Destination { get => destination; set { destination = value; Changed(); } }
    /// <summary>Явное утверждение, что выбранная папка локальна и находится вне корней синхронизации.</summary>
    public bool ConfirmedUnsyncedLocal { get => confirmed; set { confirmed = value; Changed(); } }
    /// <summary>Выбранная строка интерфейса для явного упорядочения вложений.</summary>
    public LocalImageOutputRow? SelectedRow { get => selectedRow; set { selectedRow = value; Changed(); } }
    /// <summary>Ввод блокируется во время принадлежащей модели операции или запрета из-за неопределённости.</summary>
    public bool CanEdit => !busy && !closing && !cleanup;
    /// <summary>Безопасное состояние операции без исходного текста исключения.</summary>
    public string Status => status;
    /// <summary>Явный импорт.</summary>
    public AsyncUiCommand Add { get; }
    /// <summary>Свежая проверка без вывода.</summary>
    public AsyncUiCommand Review { get; }
    /// <summary>Одна явная новая отправка без повторного воспроизведения.</summary>
    public AsyncUiCommand Save { get; }
    /// <summary>Только согласование и очистка.</summary>
    public AsyncUiCommand Recover { get; }
    /// <summary>Согласованная отмена; зафиксированные подтверждения сохраняются.</summary>
    public AsyncUiCommand Cancel { get; }
    /// <summary>Перемещает выбранный источник раньше.</summary>
    public AsyncUiCommand MoveUp { get; }
    /// <summary>Перемещает выбранный источник позже.</summary>
    public AsyncUiCommand MoveDown { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed()
    {
        PropertyChanged?.Invoke(this, new(null));
        if (commands is not null) foreach (var command in commands) command.NotifyCanExecuteChanged();
    }
    private async Task RunAsync(Func<CancellationToken, Task> action, CancellationToken token)
    {
        busy = true; using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        request.CancelAfter(TimeSpan.FromMinutes(5)); active = request; Changed();
        try { await action(request.Token); }
        catch (OperationCanceledException) { status = "Операция отменена или истёк срок ожидания. Смотрите результаты сохранения."; }
        finally { active = null; busy = false; Changed(); }
    }
    private async Task AddAsync(CancellationToken token)
    {
        var choice = await interaction.PickSourceAsync(token); if (choice is null) return;
        using (choice.Registration)
        {
            try { Items.Add(new(await output.ImportAsync(choice.Registration.Selection, choice.DisplayName, token))); }
            catch { cleanup = true; throw; }
        }
        status = "Источник добавлен. Оригинал сохраняется без изменений.";
    }
    private OutputSelection Capture() => new(OutputTransport.Download, reason, Items.Select(item => item.Capture()).ToImmutableArray());
    private async Task ReviewAsync(CancellationToken token)
    {
        var result = await output.ReviewAsync(Capture(), token);
        status = result.Plan is null ? $"Проверка: {result.Status} / {result.Issue}" : $"Проверено файлов: {result.Plan.Items.Length}. Сохранение ещё не запускалось.";
    }
    private async Task SaveAsync(CancellationToken token)
    {
        var selection = Capture();
        var target = await interaction.PickDestinationAsync(destination, confirmed, token);
        if (target is null) { status = "Папка назначения не выбрана."; return; }
        // Прежнее подтверждение остаётся видимым при отказе назначения или подготовки для нового явного намерения.
        var result = await output.ExecuteAsync(selection, target.Value, token);
        cleanup = result.CleanupRequired;
        if (result.Batch is { } batch)
        {
            Receipts.Clear();
            foreach (var item in batch.Items) Receipts.Add(Receipt(item, false));
            originalReceiptCount = Receipts.Count;
        }
        status = result.Review.Plan is null ? $"Проверка: {result.Review.Status} / {result.Review.Issue}" :
            cleanup ? "Требуется проверка результата и освобождение ресурсов. Повторное сохранение заблокировано." :
            result.Batch is null ? $"Файлы не подтверждены: {result.Issue}." : "Операция завершена. Результат каждого файла указан ниже.";
    }
    private async Task RecoverAsync(CancellationToken token)
    {
        var result = await output.RecoverCleanupAsync(token);
        while (Receipts.Count > originalReceiptCount) Receipts.RemoveAt(Receipts.Count - 1);
        foreach (var item in result.Observations) Receipts.Add(Receipt(item, true));
        cleanup = !result.CleanupCompleted;
        status = cleanup ? "Результат или освобождение ресурсов ещё не подтверждены." : "Проверка и освобождение ресурсов завершены. Повторной отправки не было.";
    }
    private string Receipt(DiskOutputItemResult item, bool reconciled)
    {
        string label = Items.FirstOrDefault(row => row.Id == item.ItemId)?.DisplayName ?? "Изображение";
        string outcome = item.Publication.Status switch
        {
            DiskOutputStatus.Published => "сохранён",
            DiskOutputStatus.Unknown => "результат не подтверждён",
            DiskOutputStatus.Cancelled => "отменён",
            DiskOutputStatus.Skipped => "не запускался",
            _ => "не сохранён"
        };
        string cleanupState = item.Cleanup is DiskOutputCleanupStatus.Released or DiskOutputCleanupStatus.NotRequired
            ? "" : "; требуется освобождение ресурсов";
        return $"{(reconciled ? "Проверка: " : "")}{label}: {outcome}{cleanupState}" +
            (item.Publication.File is { } file ? $"; {file.LogicalFileName} ({file.Length} байт)" : "");
    }
    private Task MoveAsync(int delta)
    {
        if (SelectedRow is { } row) { int index = Items.IndexOf(row); Items.Move(index, index + delta); }
        return Task.CompletedTask;
    }
    /// <summary>Отменяет и дожидается команд, затем закрывает сохранённого владельца композиции. Ошибку можно повторно обработать.</summary>
    public async ValueTask DisposeAsync()
    {
        closing = true; active?.Cancel(); Changed();
        foreach (var command in commands) await command.DisposeAsync();
        await interaction.DisposeAsync();
    }
}
