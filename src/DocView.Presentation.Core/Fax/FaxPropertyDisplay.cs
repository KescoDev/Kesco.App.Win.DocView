using System.Globalization;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Source-backed passive property formatting; database status text is not reinterpreted as delivery success.</summary>
public sealed record FaxPropertyDisplay(string Label, string Value)
{
    /// <summary>Legacy yes/no display rather than raw CLR boolean text.</summary>
    public static string Boolean(bool value) => value ? "Да" : "Нет";
    /// <summary>Legacy local human-readable transfer time.</summary>
    public static string Date(DateTimeOffset value) => value.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture);
    /// <summary>Original ErrorMessages description when present; raw code stays explicit when no description was returned.</summary>
    public static string Status(FaxSummary row) => row.Facts?.StatusMessage is { Length: > 0 } description
        ? $"{description} ({row.Status})" : row.Status == 0 ? "Успешно (0)" : $"Код статуса: {row.Status}";
    /// <summary>Full source properties for one authorized selection, without independent IO or guessed values.</summary>
    public static IReadOnlyList<FaxPropertyDisplay> For(FaxSummary? row)
    {
        if (row is null || !row.Rights.Read) return [];
        var values = new List<FaxPropertyDisplay>
        {
            new("Сохранён", Boolean(row.Saved)), new("Прочитан", Boolean(row.Read)), new("Спам", Boolean(row.Spam)),
            new("Дата", Date(row.TransferEnded)), new("Статус", Status(row)),
            new("Отправитель", row.Sender), new("Получатель", row.Recipient)
        };
        if (row.Facts is not { } facts) return values;
        values.Add(new("CSID", facts.Csid)); values.Add(new("Адрес отправителя", facts.SenderAddress));
        values.Add(new("Адрес получателя", facts.RecipientAddress));
        values.Add(new("Модем", facts.Modem)); values.Add(new("Скорость", facts.Speed.Length > 0 ? facts.Speed + " бод" : ""));
        values.Add(new("Длительность", facts.Duration.Length > 0 ? facts.Duration + " с" : ""));
        values.Add(new(row.Direction == FaxDirection.Incoming ? "Получено страниц" : "Отправлено страниц", row.Direction == FaxDirection.Incoming ? facts.ReceivedPages : facts.SentPages));
        values.Add(new("Редактор", facts.EditorName.Length > 0 ? facts.EditorName : facts.EditorId is > 0 ? $"Код {facts.EditorId}" : ""));
        values.Add(new("Изменён", facts.Edited is { } edited ? Date(edited) : ""));
        return values;
    }
    /// <inheritdoc />
    public override string ToString() => nameof(FaxPropertyDisplay);
}
