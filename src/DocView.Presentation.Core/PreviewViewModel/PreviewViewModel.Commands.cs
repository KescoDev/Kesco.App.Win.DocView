using System.ComponentModel;
using System.Globalization;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Переносимые подпись и идентификатор элемента полосы содержимого; содержит только метаданные без пикселей и объектов браузера.</summary>
public sealed record DocumentVariantChoice(DocumentContentVariant Variant)
{
    /// <summary>Постоянный идентификатор визуальной проверки, общий для адаптеров интерфейса.</summary>
    public string AutomationId => $"Preview.Variant.{Variant.Key.Kind}.{Variant.Key.Value}";
    /// <summary>Узнаваемая исходная подпись на основе независимо сопоставленных метаданных основного изображения, печатного, оригинала и проверки.</summary>
    public string Caption => Variant.Image is not { } image ? "Электронная форма" :
        string.Join(" · ", new[] { Variant.IsMain ? "Основное" : "Версия", image.IsPrinted ? image.PrintedFormName : "",
            image.HasOriginal ? "оригинал" : "", image.Format, image.SavedAt.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) }.Where(x => x.Length > 0));
}

public sealed partial class PreviewViewModel
{
    private IReadOnlyList<DocumentVariantChoice> variantChoices = [];
    private string pageNumber = "";
    private bool notifyingCommands;
    private bool thumbnailsVisible = true;
    private readonly List<AsyncUiCommand> commands = [];
    /// <summary>Отдельный ввод панели инструментов с единицы; неверный текст сохраняется, пока текущая страница остаётся видимой.</summary>
    public string PageNumber { get => pageNumber; set => Set(ref pageNumber, value ?? ""); }
    /// <summary>Привязанная полоса только метаданных; варианты и изображения страниц загружаются по требованию.</summary>
    public IReadOnlyList<DocumentVariantChoice> VariantChoices => variantChoices;
    /// <summary>Видимость миниатюр в пределах окна; скрытие отзывает область просмотра представления без изменения содержимого или кэшей.</summary>
    public bool ThumbnailsVisible { get => thumbnailsVisible; private set => Set(ref thumbnailsVisible, value); }
    /// <summary>Переключает загрузку миниатюр по требованию через компактную панель инструментов любой библиотеки интерфейса.</summary>
    public AsyncUiCommand ToggleThumbnailsCommand { get; private set; } = null!;
    /// <summary>Действия с изображением требуют разрешённого текущего кадра вне загрузки и защитных проверок редактирования.</summary>
    public bool IsImageReady => !IsBusy && !IsContentBusy && !IsTransitionBusy && Frame is not null;
    /// <summary>Намерение сменить вариант остаётся доступным во время завершения вытесненной проверки или отрисовки.</summary>
    public bool CanSelectVariant => !IsContentBusy;
    /// <summary>Последняя неожиданная ошибка команды; ожидаемые результаты проверки и загрузки остаются в Status.</summary>
    public string CommandError => commands.Select(x => x.Error).FirstOrDefault(x => x.Length > 0) ?? "";
    /// <summary>Первая страница без декодирования промежуточных страниц.</summary>
    public AsyncUiCommand FirstCommand { get; private set; } = null!;
    /// <summary>Предыдущая страница в текущих декодированных границах.</summary>
    public AsyncUiCommand PreviousCommand { get; private set; } = null!;
    /// <summary>Проверяет привязанный ввод с единицы до перехода; неверный ввод сохраняет текущий кадр.</summary>
    public AsyncUiCommand GoCommand { get; private set; } = null!;
    /// <summary>Следующая страница в текущих декодированных границах.</summary>
    public AsyncUiCommand NextCommand { get; private set; } = null!;
    /// <summary>Последняя страница без декодирования промежуточных страниц.</summary>
    public AsyncUiCommand LastCommand { get; private set; } = null!;
    /// <summary>Поворачивает только эту область просмотра, не сохранённое содержимое.</summary>
    public AsyncUiCommand RotateCommand { get; private set; } = null!;
    /// <summary>Поворот просмотра против часовой стрелки через того же владельца отрисовки.</summary>
    public AsyncUiCommand RotateLeftCommand { get; private set; } = null!;
    /// <summary>Уменьшает разрешение до явной нижней границы.</summary>
    public AsyncUiCommand ZoomOutCommand { get; private set; } = null!;
    /// <summary>Увеличивает разрешение в пределах ограничений пикселей и памяти.</summary>
    public AsyncUiCommand ZoomInCommand { get; private set; } = null!;
    /// <summary>Явное событийное копирование в архив; неопределённая запись никогда не повторяется автоматически.</summary>
    public AsyncUiCommand RequestCopyCommand { get; private set; } = null!;
    /// <summary>Принимает DocumentContentKey или выбор метаданных и выполняет существующую переносимую защитную проверку перехода.</summary>
    public AsyncUiCommand SelectVariantCommand { get; private set; } = null!;
    private void InitializeCommands(ILogger logger)
    {
        InitializeLoadCommands(logger);
        AsyncUiCommand Add(Func<CancellationToken, Task> action, Func<bool> enabled)
        {
            var command = new AsyncUiCommand((_, token) => action(token), logger, _ => enabled()); commands.Add(command); return command;
        }
        FirstCommand = Add(_ => GoToBoundaryAsync(false), () => IsImageReady && PageIndex > 0);
        PreviousCommand = Add(_ => ChangePageAsync(-1), () => IsImageReady && PageIndex > 0);
        GoCommand = Add(_ => GoToPageAsync(PageNumber), () => IsImageReady);
        NextCommand = Add(_ => ChangePageAsync(1), () => IsImageReady && PageIndex + 1 < Frame!.PageCount);
        LastCommand = Add(_ => GoToBoundaryAsync(true), () => IsImageReady && PageIndex + 1 < Frame!.PageCount);
        RotateCommand = Add(_ => RotateAsync(), () => IsImageReady);
        RotateLeftCommand = Add(_ => RotateLeftAsync(), () => IsImageReady);
        ZoomOutCommand = Add(_ => ZoomAsync(-1), () => IsImageReady);
        ZoomInCommand = Add(_ => ZoomAsync(1), () => IsImageReady);
        ToggleThumbnailsCommand = Add(_ => { ThumbnailsVisible = !ThumbnailsVisible; return Task.CompletedTask; }, () => IsImageReady);
        RequestCopyCommand = Add(RequestArchiveCopyAsync, () => CanRequestCopy && !IsCopyBusy && !IsContentBusy && !IsTransitionBusy && SelectedImage is not null);
        SelectVariantCommand = new((value, token) => SelectVariantAsync(value is DocumentVariantChoice choice ? choice.Variant.Key : (DocumentContentKey)value!, token),
            logger, value => CanSelectVariant && value is DocumentContentKey or DocumentVariantChoice);
        commands.Add(SelectVariantCommand);
        foreach (var command in commands) command.PropertyChanged += CommandChanged;
        PropertyChanged += CommandStateChanged;
    }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => PropertyChanged?.Invoke(this, new(nameof(CommandError)));
    private void CommandStateChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (notifyingCommands) return;
        notifyingCommands = true;
        try
        {
            if (args.PropertyName == nameof(Frame) && Frame is not null) PageNumber = (PageIndex + 1).ToString(CultureInfo.InvariantCulture);
            if (args.PropertyName == nameof(Variants))
            { variantChoices = Variants.Select(x => new DocumentVariantChoice(x)).ToArray(); PropertyChanged?.Invoke(this, new(nameof(VariantChoices))); }
            PropertyChanged?.Invoke(this, new(nameof(IsImageReady))); PropertyChanged?.Invoke(this, new(nameof(CanSelectVariant)));
            foreach (var command in commands) command.NotifyCanExecuteChanged();
        }
        finally { notifyingCommands = false; }
    }
    private async Task CloseCommandsAsync()
    {
        PropertyChanged -= CommandStateChanged; await Task.WhenAll(commands.Select(x => x.DisposeAsync().AsTask()));
        foreach (var command in commands) command.PropertyChanged -= CommandChanged;
    }
}
