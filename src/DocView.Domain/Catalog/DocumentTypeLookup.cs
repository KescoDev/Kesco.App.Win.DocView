namespace DocView.Domain;

/// <summary>Разделы справочника прежнего SelectTypeDialog, независимые от архивных фильтров документов.</summary>
public enum DocumentTypeLookupSection
{
    /// <summary>Все локализованные именованные типы документов.</summary>
    All,
    /// <summary>Непосредственные потомки выбранного типа без рекурсивного раскрытия.</summary>
    Children,
    /// <summary>Другие потомки того же безымянного родителя синонимов.</summary>
    Similar
}

/// <summary>Явный отделённый результат выбора типа; выбор не разрешает доступ к документам.</summary>
/// <param name="Entry">Positive directory identity and its observed localized caption.</param>
/// <param name="Descendants">Include descendants when the search executes against the authoritative directory.</param>
/// <param name="Similar">Include the catalog's similar types at search execution.</param>
public sealed record DocumentTypeLookupChoice(LookupEntry Entry,bool Descendants,bool Similar);
