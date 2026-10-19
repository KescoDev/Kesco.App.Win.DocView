using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Общие идентичность команд, названия, клавиши и проверка допуска без действий для меню документа.</summary>
internal static class DocumentMenu61
{
    internal static readonly (string Id, string Caption)[] DocumentActions = [
        ("Menu.ScannerAdd", "Сканировать изображение текущего элемента..."),
        ("Menu.NativeRendition", "Добавить новое изображение текущего элемента..."),
        ("Menu.Save", "Сохранить..."), ("Editor.Menu.SavePart", "Сохранить отдельные страницы..."),
        ("Editor.Menu.SaveFragment", "Сохранить выделенное..."), ("Editor.Menu.SaveSelectedAsStamp", "Сохранить выделенное как штамп..."),
        ("Menu.AddForm", "Добавить эл. форму текущему документу..."),
        ("Archive.AddToWork", "Добавить в работу..."), ("Archive.WorkPlaces", "Размещение в рабочих папках..."),
        ("Archive.EndWork", "Завершить работу с документом"), ("Menu.Properties", "Свойства..."),
        ("Menu.Email", "Отправить документ по эл.почте"), ("Menu.ArchiveImageOutput", "Отправить документ на выгрузку"),
        ("Editor.Menu.Delete", "Удалить часть документа"), ("Menu.NativeDocumentDelete", "Удалить из архива"),
        ("Menu.RemoveFound", "Удалить из найденного") ];
    internal static bool CanInvoke(bool alive, bool ready, bool held, bool handlerAvailable)
        => alive && ready && !held && handlerAvailable;
    internal static KeyGesture? Gesture(string id) => id switch
    {
        "Menu.Properties" => new(Key.F6),
        "Menu.Print" => new(Key.P, ModifierKeys.Control),
        "Menu.Save" => new(Key.F2), "Editor.Menu.SavePart" => new(Key.F2, ModifierKeys.Control),
        "Archive.SendMessage" => new(Key.F7), "Menu.Refresh" => new(Key.F5),
        _ => null
    };
    internal static MenuItem Add(MenuItem parent, string id, string caption, ICommand? command, object? parameter = null)
    {
        var item = new MenuItem { Header = caption, Command = command, CommandParameter = parameter,
            IsEnabled = command is not null, Icon = CommandIcons.Create(id) };
        if (Gesture(id) is { } gesture) item.InputGestureText = gesture.GetDisplayStringForCulture(System.Globalization.CultureInfo.CurrentUICulture);
        AutomationProperties.SetAutomationId(item, id); parent.Items.Add(item); return item;
    }
}

/// <summary>Одна фиксация выполнения. Делегаты не определяют цель по основному выбору после ожидания.</summary>
internal sealed record DocumentWindowAction61(Window Owner, DocumentReadContext Context, int DocumentId,
    DocumentDetails Details, DocumentImageMetadata? Image, DocumentContentKey? Variant, int PageIndex, CancellationToken Token,
    Func<bool> IsCurrent, Func<Func<CancellationToken, Task<Window>>, Task> ShowAsync);

internal sealed class DocumentWindowMenuPorts61
{
    internal Dictionary<string, Func<DocumentWindowAction61, Task>> Actions { get; } = [];
    internal Dictionary<string, Func<DocumentImageMetadata?, DocumentContentKey?, bool>> Capabilities { get; } = [];
    internal Func<string?>? HttpLink { get; init; }
    internal Func<bool?>? InWork { get; init; }
    internal Func<bool>? CanAddForm { get; init; }
    internal Func<Func<bool>, MenuItem?>? PersonFolder { get; init; }
    internal Func<DocumentWindowAction61, MenuItem?>? TypedChildren { get; init; }
    internal Action? Refresh { get; init; }
    internal Func<ValueTask>? Dispose { get; init; }
}

internal sealed class DocumentMenuCommand61(Func<bool> available, Action execute) : ICommand
{
    public bool CanExecute(object? parameter) => available();
    public void Execute(object? parameter) { if (CanExecute(parameter)) execute(); }
    public event EventHandler? CanExecuteChanged;
    internal void Update() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>Каждое независимое окно документа завершает собственное подменю лиц, включая чтения, отменённые при закрытии меню.</summary>
internal sealed class DocumentPeopleMenuLifetime61 : IAsyncDisposable
{
    internal DocumentPeopleViewModel? Active { get; set; }
    private readonly List<Task> retiring = [];
    internal Task DismissAsync()
    {
        var owned = Active; Active = null;
        if (owned is null) return Task.CompletedTask;
        retiring.RemoveAll(task => task.IsCompletedSuccessfully);
        owned.Cancel(); var task = owned.DisposeAsync().AsTask(); retiring.Add(task); return task;
    }
    public async ValueTask DisposeAsync() { await DismissAsync(); await Task.WhenAll(retiring); }
}
