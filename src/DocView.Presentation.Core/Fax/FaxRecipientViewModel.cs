using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Один выбор получателя только для чтения; общие места последних операций отклоняют вытесненные результаты и завершаются при закрытии.</summary>
public sealed class FaxRecipientViewModel(FaxRecipientService service, int actorId, string? language = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation search = new(), confirmation = new();
    private bool closed;
    private FaxRecipientQuery? capture;
    /// <summary>Черновик буквального префикса, никогда не фрагмент SQL.</summary>
    public string Prefix { get; set; } = "";
    /// <summary>Необязательная область лица, фиксируемая Search; без подмены идентификатора оператора.</summary>
    public int? PersonId { get; set; }
    /// <summary>Текущая ограниченная страница.</summary>
    public FaxRecipientPage? Page { get; private set; }
    /// <summary>Только выбор текущей страницы.</summary>
    public FaxRecipient? Selected { get; private set; }
    /// <summary>Явный результат подтверждения; простое выделение строки никогда его не устанавливает.</summary>
    public FaxRecipientSelection? Result { get; private set; }
    /// <summary>Состояния операций поставщика; выбор и подтверждение недоступны при активном чтении.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Подтверждение повторно читает текущий контакт.</summary>
    public bool IsConfirming { get; private set; }
    /// <summary>Безопасное локализованное состояние без SQL или учётных данных.</summary>
    public string Status { get; private set; } = FaxRecipientText.Get("Введите имя или номер (от двух символов).", language);
    /// <summary>Подтвердить можно только строку завершённой текущей страницы.</summary>
    public bool CanConfirm => !closed && !IsBusy && !IsConfirming && Result is null && Selected is not null;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Поиск заменяет и отменяет предыдущий, включая запоздавший ответ поставщика.</summary>
    public Task SearchAsync(int offset = 0)
    {
        if (closed || IsConfirming || Result is not null) return Task.CompletedTask;
        var query = capture = new(actorId, PersonId, Prefix.Trim(), offset);
        Selected = null; Page = null;
        if (!query.IsValid())
        {
            search.Cancel(); IsBusy = false; Status = Text("Введите имя или номер (от двух символов)."); Changed();
            return Task.CompletedTask;
        }
        Status = Text("Загрузка контактов…");
        return search.RunAsync(ct => service.SearchAsync(query, ct), page =>
        {
            Page = page; Status = Text(page.Items.Length == 0 ? "Контакты не найдены." : "Выберите контакт и подтвердите номер."); Changed();
        }, error => { Status = Error(error); Changed(); }, busy => { IsBusy = busy; Changed(); });
    }

    /// <summary>Перемещается внутри зафиксированного поиска; последующие изменения не меняют его фильтр незаметно.</summary>
    public Task PageAsync(int direction)
    {
        if (closed || IsBusy || IsConfirming || capture is null || direction is not (-1 or 1) ||
            direction < 0 && capture.Offset == 0 || direction > 0 && Page?.HasMore != true) return Task.CompletedTask;
        Prefix = capture.Prefix; PersonId = capture.PersonId;
        return SearchAsync(Math.Max(0, capture.Offset + direction * 50));
    }

    /// <summary>Выбирает только контакт текущей страницы без поиска и передачи.</summary>
    public void Select(FaxRecipient? contact)
    {
        if (closed || IsBusy || IsConfirming || Result is not null || contact is not null && Page?.Items.Contains(contact) != true) return;
        Selected = contact; Changed();
    }

    /// <summary>Явное подтверждение сохраняет точные сведения; устаревший, удалённый контакт или контакт с отозванным доступом не может стать назначением.</summary>
    public Task ConfirmAsync()
    {
        if (!CanConfirm || Selected is not { } contact) return Task.CompletedTask;
        Status = Text("Проверка выбранного контакта…");
        return confirmation.RunAsync(ct => service.ConfirmAsync(actorId, contact, ct), value =>
        { Result = value; Status = Text("Контакт подтверждён."); Changed(); },
            error => { Selected = null; Status = Error(error); Changed(); }, busy => { IsConfirming = busy; Changed(); });
    }
    private string Text(string value) => FaxRecipientText.Get(value, language);
    private string Error(Exception error) => Text(error is DeliveryRefusalException { Issue: DeliveryIssue.SourceChanged }
        ? "Контакт изменился или недоступен. Повторите поиск." : "Контакты недоступны. Проверьте DS_person и права оператора.");
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Делает оба места результатов недействительными до ожидания любого из них; после закрытия ничто не может публиковаться.</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return; closed = true;
        await Task.WhenAll(search.DisposeAsync().AsTask(), confirmation.DisposeAsync().AsTask());
        Selected = null; Page = null;
    }
}
