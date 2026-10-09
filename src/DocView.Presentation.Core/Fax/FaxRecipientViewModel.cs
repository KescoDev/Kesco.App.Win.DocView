using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One read-only recipient choice; shared latest-operation slots reject superseded results and drain on close.</summary>
public sealed class FaxRecipientViewModel(FaxRecipientService service, int actorId, string? language = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation search = new(), confirmation = new();
    private bool closed;
    private FaxRecipientQuery? capture;
    /// <summary>Literal prefix draft, never a SQL fragment.</summary>
    public string Prefix { get; set; } = "";
    /// <summary>Optional person scope, captured by Search; no substituted operator identity.</summary>
    public int? PersonId { get; set; }
    /// <summary>Current bounded page.</summary>
    public FaxRecipientPage? Page { get; private set; }
    /// <summary>Current page selection only.</summary>
    public FaxRecipient? Selected { get; private set; }
    /// <summary>Explicit confirmation result; never set merely by highlighting a row.</summary>
    public FaxRecipientSelection? Result { get; private set; }
    /// <summary>Provider operation states; selection/confirmation are unavailable while a read is active.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Confirmation rereads the current contact.</summary>
    public bool IsConfirming { get; private set; }
    /// <summary>Safe localized status, without SQL or credentials.</summary>
    public string Status { get; private set; } = FaxRecipientText.Get("Введите имя или номер (от двух символов).", language);
    /// <summary>Only a row in the completed current page may be confirmed.</summary>
    public bool CanConfirm => !closed && !IsBusy && !IsConfirming && Result is null && Selected is not null;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Search replaces and cancels the previous search, including a provider that replies late.</summary>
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

    /// <summary>Moves within the captured search; later edits do not silently change its filter.</summary>
    public Task PageAsync(int direction)
    {
        if (closed || IsBusy || IsConfirming || capture is null || direction is not (-1 or 1) ||
            direction < 0 && capture.Offset == 0 || direction > 0 && Page?.HasMore != true) return Task.CompletedTask;
        Prefix = capture.Prefix; PersonId = capture.PersonId;
        return SearchAsync(Math.Max(0, capture.Offset + direction * 50));
    }

    /// <summary>Selects only a current page contact, without lookup or transmission.</summary>
    public void Select(FaxRecipient? contact)
    {
        if (closed || IsBusy || IsConfirming || Result is not null || contact is not null && Page?.Items.Contains(contact) != true) return;
        Selected = contact; Changed();
    }

    /// <summary>Explicit confirmation retains exact facts; a stale/deleted/revoked contact cannot become a destination.</summary>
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
    /// <summary>Invalidates both result slots before awaiting either; nothing can publish after close.</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return; closed = true;
        await Task.WhenAll(search.DisposeAsync().AsTask(), confirmation.DisposeAsync().AsTask());
        Selected = null; Page = null;
    }
}
