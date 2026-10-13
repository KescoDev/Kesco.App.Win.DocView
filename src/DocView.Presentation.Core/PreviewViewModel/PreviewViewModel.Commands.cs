using System.ComponentModel;
using System.Globalization;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Portable caption/identity of a content-strip item; carries metadata only, never pixels or browser objects.</summary>
public sealed record DocumentVariantChoice(DocumentContentVariant Variant)
{
    /// <summary>Stable visual test identity shared by UI adapters.</summary>
    public string AutomationId => $"Preview.Variant.{Variant.Key.Kind}.{Variant.Key.Value}";
    /// <summary>Recognizable source caption based on independently mapped main/printed/original/audit metadata.</summary>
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
    /// <summary>Detached one-based toolbar input; invalid text is retained while the current page stays visible.</summary>
    public string PageNumber { get => pageNumber; set => Set(ref pageNumber, value ?? ""); }
    /// <summary>Bound metadata-only strip; variants and page visuals remain lazy.</summary>
    public IReadOnlyList<DocumentVariantChoice> VariantChoices => variantChoices;
    /// <summary>Window-local thumbnail visibility; hiding withdraws the view's viewport without changing content or caches.</summary>
    public bool ThumbnailsVisible { get => thumbnailsVisible; private set => Set(ref thumbnailsVisible, value); }
    /// <summary>Toggles the lazy thumbnail lane through either UI framework's compact toolbar.</summary>
    public AsyncUiCommand ToggleThumbnailsCommand { get; private set; } = null!;
    /// <summary>Image actions require an authorized current frame outside loads and edit guards.</summary>
    public bool IsImageReady => !IsBusy && !IsContentBusy && !IsTransitionBusy && Frame is not null;
    /// <summary>Variant selection remains separate from page decoding and is disabled during the edit guard.</summary>
    public bool CanSelectVariant => !IsContentBusy && !IsTransitionBusy;
    /// <summary>Last unexpected command failure; expected validation/loading outcomes remain in Status.</summary>
    public string CommandError => commands.Select(x => x.Error).FirstOrDefault(x => x.Length > 0) ?? "";
    /// <summary>First page, without decoding intervening pages.</summary>
    public AsyncUiCommand FirstCommand { get; private set; } = null!;
    /// <summary>Previous page within current decoded bounds.</summary>
    public AsyncUiCommand PreviousCommand { get; private set; } = null!;
    /// <summary>Validates the bound one-based input before moving; invalid input preserves the current frame.</summary>
    public AsyncUiCommand GoCommand { get; private set; } = null!;
    /// <summary>Next page within current decoded bounds.</summary>
    public AsyncUiCommand NextCommand { get; private set; } = null!;
    /// <summary>Last page, without decoding intervening pages.</summary>
    public AsyncUiCommand LastCommand { get; private set; } = null!;
    /// <summary>Rotates only this viewport, never stored content.</summary>
    public AsyncUiCommand RotateCommand { get; private set; } = null!;
    /// <summary>Counterclockwise view-only rotation using the same rendering owner.</summary>
    public AsyncUiCommand RotateLeftCommand { get; private set; } = null!;
    /// <summary>Reduces resolution to the explicit lower bound.</summary>
    public AsyncUiCommand ZoomOutCommand { get; private set; } = null!;
    /// <summary>Increases resolution within the pixel/memory budget.</summary>
    public AsyncUiCommand ZoomInCommand { get; private set; } = null!;
    /// <summary>Explicit event-driven archive copy; never automatically retries uncertain writes.</summary>
    public AsyncUiCommand RequestCopyCommand { get; private set; } = null!;
    /// <summary>Accepts a DocumentContentKey or metadata choice and runs the existing portable transition guard.</summary>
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
