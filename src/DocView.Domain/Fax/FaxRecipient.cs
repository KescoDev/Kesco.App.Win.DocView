using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Один видимый по SID контакт лица, независимый от строки факса и её разрешения Send.</summary>
public sealed record FaxRecipient(int ContactId, int PersonId, int? PersonLinkId, string Name,
    string Number, string Description, int ContactTypeId, int Category)
{
    /// <summary>Ограничивает значения справочника; допускается только прежняя категория факса 3.</summary>
    public bool IsValid() => ContactId > 0 && PersonId > 0 && (PersonLinkId is null or > 0) &&
        Category == 3 && ContactTypeId > 0 && Name is { Length: > 0 and <= 512 } &&
        Number is { Length: > 0 and <= 64 } && !Number.Any(char.IsControl) &&
        Description is { Length: <= 2048 };
    /// <summary>Не включает номер набора в случайное форматирование.</summary>
    public override string ToString() => nameof(FaxRecipient);
}

/// <summary>Ограниченный поиск по началу строки; требуется область лица либо фактическое начало строки.</summary>
public sealed record FaxRecipientQuery(int ActorId, int? PersonId, string Prefix, int Offset = 0)
{
    /// <summary>Запрещает неограниченную выгрузку справочника контактов и неограниченное смещение.</summary>
    public bool IsValid() => ActorId > 0 && (PersonId is null or > 0) && Prefix is { Length: <= 128 } &&
        !Prefix.Any(char.IsControl) && (PersonId.HasValue || Prefix.Trim().Length >= 2) && Offset is >= 0 and <= 1000000;
}

/// <summary>Не более пятидесяти контактов; одинаковые телефоны сохраняют отдельные идентификаторы контактов.</summary>
public sealed record FaxRecipientPage(ImmutableArray<FaxRecipient> Items, bool HasMore);

/// <summary>Явно подтверждённый контакт и точное определённое назначение одного зафиксированного оператора.</summary>
public sealed record FaxRecipientSelection(int ActorId, FaxRecipient Contact, string DialNumber)
{
    /// <summary>Только международные числовые назначения; префиксы страны и офиса не угадываются.</summary>
    public bool IsValid() => ActorId > 0 && Contact is not null && Contact.IsValid() &&
        DialNumber is { Length: >= 4 and <= 64 } && DialNumber[0] == '+' && DialNumber.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;
    /// <summary>Не раскрывает назначение стандартным форматированием.</summary>
    public override string ToString() => nameof(FaxRecipientSelection);
}
