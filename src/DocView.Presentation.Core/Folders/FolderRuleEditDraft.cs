using System.Globalization;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Одна отдельная строка условия правила; включение является выбором черновика интерфейса и сохраняется как типизированное значение, допускающее null.</summary>
public sealed class FolderRuleCondition(string key, string caption, LookupKind? lookup, bool document, bool enabled, string value)
{
    /// <summary>Фиксированный ключ условия редактора правил, а не SQL-идентификатор от пользователя.</summary>
    public string Key { get; } = key;
    /// <summary>Узнаваемая подпись условия прежней системы.</summary>
    public string Caption { get; } = caption;
    /// <summary>Необязательное семейство каталога для явного выбора с загрузкой по требованию.</summary>
    public LookupKind? Lookup { get; } = lookup;
    /// <summary>Использует существующую форму поиска документов только для чтения вместо поиска в справочнике.</summary>
    public bool IsDocument { get; } = document;
    /// <summary>Неактивные условия остаются черновиками до явного включения; отдельного столбца Enabled нет.</summary>
    public bool Enabled { get; set; } = enabled;
    /// <summary>Исходный текст сообщения или один типизированный идентификатор в редактируемой строке; разбирается только на границе сохранения.</summary>
    public string Value { get; set; } = value;
}

/// <summary>Состояние редактора, независимое от библиотеки интерфейса, для View правил WPF; отмена отбрасывает его без записи.</summary>
public sealed class FolderRuleEditDraft
{
    private FolderRuleDefinition basis;
    /// <summary>Зафиксированная полная версия; null означает новое правило.</summary>
    public FolderRuleSnapshot? Original { get; }
    /// <summary>Пробелы удаляются только Application при сохранении.</summary>
    public string Name { get; set; }
    /// <summary>Текущее направление сообщения; менять через SetMode для сохранения исходных правил отключения.</summary>
    public FolderRuleMode Mode => basis.Mode;
    /// <summary>Независимые признаки раскрытия типа, включая выбор только точного совпадения.</summary>
    public FolderRuleTypeExpansion TypeExpansion { get; set; }
    /// <summary>Девять видимых строк условий выбранного направления, перестраиваемых только при смене режима.</summary>
    public IReadOnlyList<FolderRuleCondition> Conditions { get; private set; }

    /// <summary>Фиксирует неизменяемые исходные данные без удержания ресурсов интерфейса, соединения или поставщика.</summary>
    public FolderRuleEditDraft(FolderRuleSnapshot? original)
    {
        Original = original; basis = original?.Definition ?? new(""); Name = basis.Name;
        TypeExpansion = basis.TypeExpansion; Conditions = Rows(basis);
    }
    /// <summary>Явная смена направления отключает противоположного участника, как FolderRule.OnModeChanged.</summary>
    public void SetMode(FolderRuleMode mode)
    {
        if (mode == Mode) return;
        var previous = Conditions.ToDictionary(x => x.Key);
        basis = basis with { Mode = mode, SenderId = mode == FolderRuleMode.Sent ? null : basis.SenderId,
            RecipientId = mode == FolderRuleMode.Received ? null : basis.RecipientId };
        Conditions = Array.AsReadOnly(Rows(basis).Select(row => previous.GetValueOrDefault(row.Key) ?? row).ToArray());
    }
    /// <summary>Создаёт свежий типизированный запрос; неверные или пустые включённые значения вызывают ошибку до записи поставщика.</summary>
    public FolderRuleDefinition Capture(bool validate = true)
    {
        var map = Conditions.ToDictionary(x => x.Key);
        int? Id(string key, int? retained = null)
        {
            if (!map.TryGetValue(key, out var row)) return retained;
            if (!row.Enabled) return null;
            if (!int.TryParse(row.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0)
                throw new ArgumentException($"Условие «{row.Caption}»: выберите один положительный код.");
            return id;
        }
        var text = map["MessageText"];
        var value = basis with { Name = Name, TypeExpansion = TypeExpansion,
            SenderId = Id("SenderId", basis.SenderId), RecipientId = Id("RecipientId", basis.RecipientId),
            SignerId = Id("SignerId"), TypeId = Id("TypeId"), PersonId = Id("PersonId"),
            RelatedDocumentId = Id("RelatedDocumentId"), MessageText = text.Enabled ? text.Value : null,
            NotSignerId = Id("NotSignerId"), NotPersonId = Id("NotPersonId"), UnrelatedDocumentId = Id("UnrelatedDocumentId") };
        if (validate) value.Validate(); return value;
    }
    private static IReadOnlyList<FolderRuleCondition> Rows(FolderRuleDefinition d)
    {
        FolderRuleCondition Id(string key, string caption, int? value, LookupKind? lookup = null, bool document = false) =>
            new(key, caption, lookup, document, value.HasValue, value?.ToString(CultureInfo.InvariantCulture) ?? "");
        return Array.AsReadOnly(new[]
        {
            d.Mode == FolderRuleMode.Sent ? Id("RecipientId", "Сообщение получено сотрудником", d.RecipientId, LookupKind.Employee)
                : Id("SenderId", "Сообщение отправлено сотрудником", d.SenderId, LookupKind.Employee),
            new FolderRuleCondition("MessageText", "Сообщение содержит текст", null, false, d.MessageText is not null, d.MessageText ?? ""),
            Id("SignerId", "Документ подписан сотрудником", d.SignerId, LookupKind.Employee),
            Id("TypeId", "Тип документа", d.TypeId, LookupKind.DocumentType),
            Id("PersonId", "Документ связан с лицом", d.PersonId, LookupKind.Person),
            Id("RelatedDocumentId", "Документ связан с документом", d.RelatedDocumentId, document: true),
            Id("NotSignerId", "Документ не подписан сотрудником", d.NotSignerId, LookupKind.Employee),
            Id("NotPersonId", "Документ не связан с лицом", d.NotPersonId, LookupKind.Person),
            Id("UnrelatedDocumentId", "Документ не связан с документом", d.UnrelatedDocumentId, document: true)
        });
    }
}
