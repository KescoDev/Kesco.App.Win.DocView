using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Текущие сведения только для создания; сохранённого идентификатора документа и исходного состояния одновременных правок ещё нет.</summary>
/// <remarks>AnySelectedPersonVisible preserves the original existence check, not an all-person authorization
/// predicate. CountryConfirmationRequired comes from the original type/country query result. Neither is a
/// replacement for server restrictions or proof of native save capability.</remarks>
public sealed record DocumentCreationFacts(int TypeId, bool HasCustomName, bool AnySelectedPersonVisible,
    bool CountryConfirmationRequired);

/// <summary>Отдельные нормализованный кандидат и явные решения; исходный пользовательский ввод неизменен.</summary>
public sealed record DocumentCreationValidation(DocumentPropertyDraft Candidate,
    ImmutableArray<DocumentPropertyIssue> Errors, ImmutableArray<DocumentPropertyIssue> Confirmations)
{
    /// <summary>Только структурная и предметная допустимость; подтверждения, текущие права и серверные возможности остаются обязательными.</summary>
    public bool IsValid => Errors.IsEmpty;
}

/// <summary>Чистая проверка создания AddDBDoc без выдуманного сохранённого документа и применения ограничений редактирования существующих свойств.</summary>
/// <remarks>Application supplies current facts and local business day. Original SQL normalization/triggers and
/// type/template defaults remain separate. DIV-121 requires explicit acceptance and blocks absent visible persons;
/// it does not change the original person query's any-match meaning. MissingNumber requires a renewed NoNumber draft.</remarks>
public static class DocumentCreationRules
{
    /// <summary>Фиксирует прежние реквизиты с удалёнными краевыми пробелами, пределы полей и каждое подтверждение нового документа без ввода-вывода и изменений.</summary>
    public static DocumentCreationValidation Review(DocumentPropertyDraft input, DocumentCreationFacts facts, DateOnly localToday)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(input.Values); ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(input.Values.Name); ArgumentNullException.ThrowIfNull(input.Values.Number);
        ArgumentNullException.ThrowIfNull(input.Values.Description);
        var values = input.Values with
        {
            Name = input.UseCustomName ? input.Values.Name.Trim() : "",
            Number = input.NoNumber ? "" : input.Values.Number.Trim(),
            Description = input.Values.Description.Trim()
        };
        var candidate = input with { Values = values };
        var errors = ImmutableArray.CreateBuilder<DocumentPropertyIssue>();
        var confirmations = ImmutableArray.CreateBuilder<DocumentPropertyIssue>();
        if (values.TypeId <= 0 || facts.TypeId != values.TypeId) errors.Add(DocumentPropertyIssue.InvalidType);
        if (values.Name.Length > 100 || values.Number.Length > 50 || values.Description.Length > 500)
            errors.Add(DocumentPropertyIssue.FieldTooLong);
        if (values.Date is { Year: < 1753 }) errors.Add(DocumentPropertyIssue.InvalidDate);
        if (input.EditablePersonIds.IsDefaultOrEmpty) errors.Add(DocumentPropertyIssue.MissingPersons);
        else if (input.EditablePersonIds.Length > 1024 || input.EditablePersonIds.Any(x => x <= 0) ||
            input.EditablePersonIds.Distinct().Count() != input.EditablePersonIds.Length || !facts.AnySelectedPersonVisible)
            errors.Add(DocumentPropertyIssue.InvalidPersons);
        else if (input.EditablePersonIds.Length == 1 && values.TypeId != 2167)
            confirmations.Add(DocumentPropertyIssue.SinglePerson);
        if (facts.HasCustomName && values.Name.Length == 0) confirmations.Add(DocumentPropertyIssue.MissingCustomName);
        if (!input.NoNumber)
        {
            if (values.Number.Length == 0) confirmations.Add(DocumentPropertyIssue.MissingNumber);
            else if (!values.Number.Any(char.IsDigit)) confirmations.Add(DocumentPropertyIssue.NumberWithoutDigits);
        }
        if (values.Date is null) confirmations.Add(DocumentPropertyIssue.MissingDate);
        else if (values.Date > localToday) confirmations.Add(DocumentPropertyIssue.FutureDate);
        if (facts.CountryConfirmationRequired) confirmations.Add(DocumentPropertyIssue.CountryMismatch);
        return new(candidate, errors.ToImmutable(), confirmations.ToImmutable());
    }
}
