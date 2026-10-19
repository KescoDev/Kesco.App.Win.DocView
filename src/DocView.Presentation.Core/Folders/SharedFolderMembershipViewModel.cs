using System.ComponentModel;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Модель представления ввода и подтверждения общей папки; проверка и зафиксированное намерение записи не принадлежат конкретному View.</summary>
/// <remarks>Owns its controller, command tasks and draft. The confirmation delegate is a UI adapter that must
/// close on owner shutdown; it never performs a write. Explicit Apply captures identities before confirmation,
/// rechecks cancellation afterwards and invokes the original scoped transaction once. No owner work semantics.</remarks>
public sealed class SharedFolderMembershipViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly SharedFolderCommandsViewModel controller;
    private readonly bool? present;
    private readonly Func<Task<bool>> confirmRemoval;
    private string input, error = "";
    private bool stopping;
    private Task? disposal;
    /// <summary>Заполняет отдельный ввод и фиксирует точный режим команды входящей папки.</summary>
    public SharedFolderMembershipViewModel(SharedFolderCommandsViewModel controller, bool? present, IReadOnlyList<int>? identities,
        Func<Task<bool>> confirmRemoval, ILogger logger)
    {
        this.controller = controller; this.present = present; this.confirmRemoval = confirmRemoval; input = string.Join(";", identities ?? []);
        ApplyCommand = new((_, token) => ApplyAsync(token), logger, _ => CanApply);
        RefreshCommand = new((_, _) => controller.LoadAsync(), logger, _ => !stopping && !controller.IsBusy && !ApplyCommand.IsRunning);
        controller.PropertyChanged += Changed; ApplyCommand.PropertyChanged += Changed; RefreshCommand.PropertyChanged += Changed;
    }
    /// <summary>Точный типизированный черновик; изменения не выполняют записи и делают прежнее сообщение проверки недействительным.</summary>
    public string Input
    { get => input; set { if (input == value) return; input = value ?? ""; error = ""; Changed(this, new(nameof(Input))); } }
    /// <summary>Ввод заблокирован на всё время подтверждения и записи, чтобы другая строка не перенаправила зафиксированное намерение.</summary>
    public bool IsInputEnabled => !stopping && !controller.IsBusy && !ApplyCommand.IsRunning;
    /// <summary>Подтверждённые поставщиком полномочия и непустой черновик разрешают Apply; подробная проверка идентификаторов выполняется в Core.</summary>
    public bool CanApply => present is not null && !stopping && !controller.IsBusy && !controller.IsUncertain && controller.Available && Input.Length > 0;
    /// <summary>Безопасная ошибка в строке или исходный результат контроллера.</summary>
    public string Status => error.Length > 0 ? error : ApplyCommand.Error.Length > 0 ? ApplyCommand.Error : RefreshCommand.Error.Length > 0 ? RefreshCommand.Error : controller.Status;
    /// <summary>Узнаваемый текст свойств из разрешённого снимка папки.</summary>
    public string Details => controller.CurrentSharedFolder is { } folder ? $"Владелец: {folder.OwnerName}\nДоступ: {(folder.Access == SharedFolderAccess.FullAccess ? "полный доступ к расположениям этой папки" : "только чтение")}" : "Проверка общего доступа…";
    /// <summary>Одна подтверждённая команда принадлежности входящей папке; не может выполнять записи архива или корня.</summary>
    public AsyncUiCommand ApplyCommand { get; }
    /// <summary>Явное достоверное согласование, никогда не автоматический повтор записи.</summary>
    public AsyncUiCommand RefreshCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    private async Task ApplyAsync(CancellationToken token)
    {
        if (!IdentityInput.TryParse(Input, 100, out var captured, out error)) { Changed(this, new(null)); return; }
        if (present == false && !await confirmRemoval()) return;
        token.ThrowIfCancellationRequested(); if (stopping) return;
        int version = controller.CommittedVersion; await controller.ChangeAsync(captured, present!.Value);
        if (version != controller.CommittedVersion && !stopping) Input = "";
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    { PropertyChanged?.Invoke(this, new(null)); ApplyCommand.NotifyCanExecuteChanged(); RefreshCommand.NotifyCanExecuteChanged(); }
    /// <summary>Отменяет контроллер, дожидается всех принятых действий и отсоединяет заимствованное наблюдение; повторный вызов безопасен.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= CloseAsync());
    private async Task CloseAsync()
    {
        stopping = true; controller.CancelCurrent(); Changed(this, new(null));
        try
        {
            await SearchWindowShutdown.DrainAllAsync(() => controller.DisposeAsync().AsTask(),
                () => Task.WhenAll(ApplyCommand.DisposeAsync().AsTask(), RefreshCommand.DisposeAsync().AsTask()));
        }
        finally { controller.PropertyChanged -= Changed; ApplyCommand.PropertyChanged -= Changed; RefreshCommand.PropertyChanged -= Changed; }
    }
}
