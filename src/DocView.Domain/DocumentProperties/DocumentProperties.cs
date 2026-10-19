using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Независимые разрешения свойств документа; доступность чтения источника сама по себе не даёт редактирования.</summary>
[Flags]
public enum DocumentPropertyFields
{
    /// <summary>Изменение свойств запрещено.</summary>
    None = 0,
    /// <summary>Классификация документа.</summary>
    Type = 1,
    /// <summary>Необязательное собственное имя, отдельное от названия типа.</summary>
    Name = 2,
    /// <summary>Номер документа и относящийся только к представлению выбор отсутствия номера.</summary>
    Number = 4,
    /// <summary>Предметная дата с допустимым null.</summary>
    Date = 8,
    /// <summary>Защита от наследуемого доступа через связи документов.</summary>
    Protection = 16,
    /// <summary>Свободное описание документа.</summary>
    Description = 32,
    /// <summary>Явный выбор лиц позиции ноль с сохранением производных ролей.</summary>
    Persons = 64,
    /// <summary>Все поля с последующим ограничением правилами подписей, данных и типа.</summary>
    All = Type | Name | Number | Date | Protection | Description | Persons
}

/// <summary>Сохранённые реквизиты для проверки свойств и условной замены; флажки интерфейса и вычисляемые названия здесь не хранятся.</summary>
public sealed record DocumentPropertyValues(int TypeId, string Name, string Number, DateOnly? Date, bool Protected, string Description);

/// <summary>Исходная версия ролей лиц; строки позиции ноль редактируемы, производные и подписанные сведения защищены поставщиком.</summary>
public sealed record DocumentPropertyPerson(int Id, int PersonId, byte Position, int ModifiedBy, DateTime ModifiedAt, bool SignatureProtected);

/// <summary>Полная версия подписи, важная для защиты правок и лиц; геометрия удерживается только для сравнения одновременных изменений.</summary>
public sealed record DocumentPropertySignature(int Id, int? ImageId, int ActorId, int EmployeeForId, DateTime SignedAt,
    byte Kind, int? StampId, int? Page, int? X, int? Y, int? Zoom, int? Rotation);

/// <summary>Ограниченное неизменное разрешённое исходное состояние редактирования, включая сведения, способные аннулировать право во время проверки.</summary>
/// <remarks>Provider materializes this for the captured read origin. All arrays are immutable; full equality, not only
/// ModifiedAt, participates in concurrency control. Stores independently recheck it within their owning original
/// provider workflow; a separate read-only preflight does not promise atomic write authority.</remarks>
public sealed record DocumentPropertySnapshot(int DocumentId, int ActorId, DocumentPropertyValues Values,
    DateTime? PersistedDate, int SavedBy, int ModifiedBy, DateTime ModifiedAt, DateTime SavedAt,
    ImmutableArray<DocumentPropertyPerson> Persons, ImmutableArray<DocumentPropertySignature> Signatures,
    bool HasElectronicData, bool HasCustomName, int AutoNumberMode,
    DocumentPropertyFields AllowedFields)
{
    /// <summary>Любая подпись, включая внутреннее использование 101, включает исходные серверные ограничения типа, номера и даты.</summary>
    public bool HasAnySignature => !Signatures.IsDefaultOrEmpty;
    /// <summary>Прежние визуальные ограничения исключают внутреннее использование 101, но включают штамп 100.</summary>
    public bool HasNonInternalSignature => !Signatures.IsDefault && Signatures.Any(x => x.Kind != 101);
    /// <summary>Сравнивает зафиксированные свойства, лица и возможности без ссылочного сравнения массивов.</summary>
    public bool HasSameRevision(DocumentPropertySnapshot other) => DocumentId == other.DocumentId && ActorId == other.ActorId &&
        Values == other.Values && PersistedDate == other.PersistedDate && SavedBy == other.SavedBy &&
        ModifiedBy == other.ModifiedBy && ModifiedAt == other.ModifiedAt && SavedAt == other.SavedAt &&
        HasElectronicData == other.HasElectronicData && HasCustomName == other.HasCustomName && HasAnySignature == other.HasAnySignature &&
        HasNonInternalSignature == other.HasNonInternalSignature && AutoNumberMode == other.AutoNumberMode &&
        AllowedFields == other.AllowedFields && !Persons.IsDefault && !other.Persons.IsDefault && Persons.SequenceEqual(other.Persons) &&
        !Signatures.IsDefault && !other.Signatures.IsDefault && Signatures.SequenceEqual(other.Signatures);
}

/// <summary>Отделённый ввод свойств, зафиксированный до асинхронной проверки; изменения требуют новой проверки и новых подтверждений.</summary>
public sealed record DocumentPropertyDraft(DocumentPropertyValues Values, bool UseCustomName, bool NoNumber,
    ImmutableArray<int> EditablePersonIds);

/// <summary>Текущие сведения типа и страны для прежних правил подтверждения, прочитанные точно для этого черновика.</summary>
/// <remarks>Country confirmation preserves the source current-directory check rather than inferring residence from
/// translated captions or historical person labels. The provider must resolve these facts again before writing.</remarks>
public sealed record DocumentPropertyFacts(int TypeId, bool HasCustomName, bool CountryConfirmationRequired, bool PersonsAuthorized);

/// <summary>Именованные блокирующие ошибки и явные подтверждения операции свойств.</summary>
public enum DocumentPropertyIssue
{
    /// <summary>Выбранный тип документа отсутствует или неверен.</summary>
    InvalidType,
    /// <summary>Имя, номер или описание превышают предел сохраняемого поля.</summary>
    FieldTooLong,
    /// <summary>Дата не представима существующим контрактом хранения.</summary>
    InvalidDate,
    /// <summary>Поле только для чтения отличается от исходного значения.</summary>
    ReadOnlyChanged,
    /// <summary>Требуется хотя бы одно лицо.</summary>
    MissingPersons,
    /// <summary>Выбранные лица неверны или содержат производную роль.</summary>
    InvalidPersons,
    /// <summary>Явно подтвердить отсутствие необязательного собственного имени.</summary>
    MissingCustomName,
    /// <summary>Явно подтвердить будущую дату.</summary>
    FutureDate,
    /// <summary>Выбрать отсутствие номера либо вернуться к редактированию; отмена не запускает неявное сохранение.</summary>
    MissingNumber,
    /// <summary>Выбрать сохранение номера только из букв, отсутствие номера либо отмену.</summary>
    NumberWithoutDigits,
    /// <summary>Явно подтвердить исходное предупреждение об одном лице.</summary>
    SinglePerson,
    /// <summary>Явно подтвердить несовпадение типа и страны.</summary>
    CountryMismatch,
    /// <summary>Явно подтвердить отсутствие предметной даты при создании документа.</summary>
    MissingDate
}

/// <summary>Чистый результат проверки; ошибки блокируют все записи, подтверждения разрешают только зафиксированного кандидата.</summary>
public sealed record DocumentPropertyValidation(DocumentPropertyValues Candidate, ImmutableArray<DocumentPropertyIssue> Errors,
    ImmutableArray<DocumentPropertyIssue> Confirmations, DocumentPropertyFields EditableFields)
{
    /// <summary>True, только если черновик удовлетворяет всем блокирующим правилам; подтверждения всё ещё требуют явного принятия.</summary>
    public bool IsValid => Errors.IsEmpty;
}

/// <summary>Прежняя предварительная проверка свойств, изолированная от элементов интерфейса, SQL, внешнего поиска и системных часов.</summary>
/// <remarks>Used by DocumentPropertyService review/save. Caller supplies current facts and local business day.
/// Original server triggers retain special number/stock/accounting rules and final authority. DIV-068/069 ensure
/// Cancel cannot write and readonly fields never become cleared values during visual reconstruction.</remarks>
public static class DocumentPropertyRules
{
    /// <summary>Ограничивает редактируемые поля по сохранённым подписям и данным независимо от доступности элементов WPF.</summary>
    public static DocumentPropertyFields EditableFields(DocumentPropertySnapshot snapshot, DocumentPropertyFacts facts)
    {
        var fields = snapshot.AllowedFields;
        if (snapshot.HasElectronicData || snapshot.HasAnySignature) fields &= ~DocumentPropertyFields.Type;
        if (snapshot.HasAnySignature) fields &= ~(DocumentPropertyFields.Number | DocumentPropertyFields.Date);
        if (snapshot.HasElectronicData && snapshot.AutoNumberMode == 2) fields &= ~DocumentPropertyFields.Number;
        if (snapshot.HasNonInternalSignature) fields &= ~(DocumentPropertyFields.Name | DocumentPropertyFields.Protection);
        if (!facts.HasCustomName) fields &= ~DocumentPropertyFields.Name;
        return fields;
    }

    /// <summary>Оценивает зафиксированный черновик без изменения и обращения к внешнему состоянию.</summary>
    public static DocumentPropertyValidation Review(DocumentPropertySnapshot original, DocumentPropertyDraft draft,
        DocumentPropertyFacts facts, DateOnly localToday)
    {
        ArgumentNullException.ThrowIfNull(original); ArgumentNullException.ThrowIfNull(draft); ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(draft.Values.Name); ArgumentNullException.ThrowIfNull(draft.Values.Number);
        ArgumentNullException.ThrowIfNull(draft.Values.Description);
        var errors = ImmutableArray.CreateBuilder<DocumentPropertyIssue>(); var confirmations = ImmutableArray.CreateBuilder<DocumentPropertyIssue>();
        var before = original.Values; var input = draft.Values; var fields = EditableFields(original, facts);
        var independentFields = EditableFields(original, facts with { HasCustomName = true });
        bool Can(DocumentPropertyFields field) => (fields & field) == field;
        void Locked(DocumentPropertyFields field, bool changed) { if (!Can(field) && changed) errors.Add(DocumentPropertyIssue.ReadOnlyChanged); }
        bool namePermission = (independentFields & DocumentPropertyFields.Name) != 0;
        string name = namePermission ? facts.HasCustomName && draft.UseCustomName ? input.Name.Trim() : "" : before.Name;
        var candidate = input with { Name = name, Number = draft.NoNumber ? "" : input.Number };
        if (input.TypeId <= 0 || facts.TypeId != input.TypeId) errors.Add(DocumentPropertyIssue.InvalidType);
        if (candidate.Name.Length > 100 || candidate.Number.Length > 50 || candidate.Description.Length > 500) errors.Add(DocumentPropertyIssue.FieldTooLong);
        if (candidate.Date is { Year: < 1753 }) errors.Add(DocumentPropertyIssue.InvalidDate);
        Locked(DocumentPropertyFields.Type, candidate.TypeId != before.TypeId);
        if (!namePermission && (input.Name != before.Name || draft.UseCustomName != (before.Name.Length > 0)))
            errors.Add(DocumentPropertyIssue.ReadOnlyChanged);
        Locked(DocumentPropertyFields.Number, candidate.Number != before.Number);
        Locked(DocumentPropertyFields.Date, candidate.Date != before.Date);
        Locked(DocumentPropertyFields.Protection, candidate.Protected != before.Protected);
        Locked(DocumentPropertyFields.Description, candidate.Description != before.Description);
        if (draft.EditablePersonIds.IsDefault || draft.EditablePersonIds.Length > 1024 || draft.EditablePersonIds.Any(x => x <= 0) ||
            draft.EditablePersonIds.Distinct().Count() != draft.EditablePersonIds.Length || original.Persons.IsDefault || !facts.PersonsAuthorized)
            errors.Add(DocumentPropertyIssue.InvalidPersons);
        else
        {
            var derived = original.Persons.Where(x => x.Position != 0 || x.SignatureProtected).Select(x => x.PersonId).ToHashSet();
            if (draft.EditablePersonIds.Any(derived.Contains)) errors.Add(DocumentPropertyIssue.InvalidPersons);
            var previous = original.Persons.Where(x => x.Position == 0 && !derived.Contains(x.PersonId)).Select(x => x.PersonId).Distinct().ToHashSet();
            Locked(DocumentPropertyFields.Persons, !previous.SetEquals(draft.EditablePersonIds));
            int personCount = derived.Union(draft.EditablePersonIds).Count();
            if (original.Persons.Count(x => derived.Contains(x.PersonId)) + draft.EditablePersonIds.Length > 1024)
                errors.Add(DocumentPropertyIssue.InvalidPersons);
            if (personCount == 0) errors.Add(DocumentPropertyIssue.MissingPersons);
            // Preserve the source passport exception only in the changed-property branch.
            if (personCount == 1 && (candidate == before || candidate.TypeId != 2167)) confirmations.Add(DocumentPropertyIssue.SinglePerson);
        }
        if (Can(DocumentPropertyFields.Name) && facts.HasCustomName && candidate.Name.Length == 0 &&
            !(original.ModifiedBy == original.ActorId && input.TypeId == before.TypeId)) confirmations.Add(DocumentPropertyIssue.MissingCustomName);
        if (candidate.Date > localToday && !(original.ModifiedBy == original.ActorId && candidate.Date == before.Date))
            confirmations.Add(DocumentPropertyIssue.FutureDate);
        if (Can(DocumentPropertyFields.Number) && !draft.NoNumber && candidate.Number != before.Number)
        {
            if (candidate.Number.Length == 0) confirmations.Add(DocumentPropertyIssue.MissingNumber);
            else if (!candidate.Number.Any(char.IsDigit)) confirmations.Add(DocumentPropertyIssue.NumberWithoutDigits);
        }
        if (facts.CountryConfirmationRequired) confirmations.Add(DocumentPropertyIssue.CountryMismatch);
        return new(candidate, errors.Distinct().ToImmutableArray(), confirmations.Distinct().ToImmutableArray(), fields);
    }
}
