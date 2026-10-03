using System.Globalization;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One detached rule condition row; enabled is a UI draft choice, persisted as a nullable typed value.</summary>
public sealed class FolderRuleCondition(string key, string caption, LookupKind? lookup, bool document, bool enabled, string value)
{
    /// <summary>Fixed condition key used by the rule editor, never a SQL identifier supplied by the user.</summary>
    public string Key { get; } = key;
    /// <summary>Recognizable legacy condition caption.</summary>
    public string Caption { get; } = caption;
    /// <summary>Optional catalog family for explicit, lazy selection.</summary>
    public LookupKind? Lookup { get; } = lookup;
    /// <summary>Uses the existing read-only document search chooser rather than a directory lookup.</summary>
    public bool IsDocument { get; } = document;
    /// <summary>Inactive conditions remain drafts until explicitly enabled; no separate Enabled column exists.</summary>
    public bool Enabled { get; set; } = enabled;
    /// <summary>Raw message text or one typed identity as an editable string; parsed only at the save boundary.</summary>
    public string Value { get; set; } = value;
}

/// <summary>Framework-neutral editor state used by the WPF rule View; Cancel discards it without writes.</summary>
public sealed class FolderRuleEditDraft
{
    private FolderRuleDefinition basis;
    /// <summary>Captured complete revision; null denotes a new rule.</summary>
    public FolderRuleSnapshot? Original { get; }
    /// <summary>Trimmed only by Application on save.</summary>
    public string Name { get; set; }
    /// <summary>Current message direction; change through SetMode to preserve source disabling semantics.</summary>
    public FolderRuleMode Mode => basis.Mode;
    /// <summary>Independent type expansion flags, including for an exact-only choice.</summary>
    public FolderRuleTypeExpansion TypeExpansion { get; set; }
    /// <summary>Nine visible condition rows for the selected direction, rebuilt only when mode changes.</summary>
    public IReadOnlyList<FolderRuleCondition> Conditions { get; private set; }

    /// <summary>Captures immutable source data without holding any UI, connection or provider resource.</summary>
    public FolderRuleEditDraft(FolderRuleSnapshot? original)
    {
        Original = original; basis = original?.Definition ?? new(""); Name = basis.Name;
        TypeExpansion = basis.TypeExpansion; Conditions = Rows(basis);
    }
    /// <summary>Explicit direction change disables the opposite participant, like FolderRule.OnModeChanged.</summary>
    public void SetMode(FolderRuleMode mode)
    {
        if (mode == Mode) return;
        var previous = Conditions.ToDictionary(x => x.Key);
        basis = basis with { Mode = mode, SenderId = mode == FolderRuleMode.Sent ? null : basis.SenderId,
            RecipientId = mode == FolderRuleMode.Received ? null : basis.RecipientId };
        Conditions = Array.AsReadOnly(Rows(basis).Select(row => previous.GetValueOrDefault(row.Key) ?? row).ToArray());
    }
    /// <summary>Produces a fresh typed request; invalid/empty enabled values fail before any provider write.</summary>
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
