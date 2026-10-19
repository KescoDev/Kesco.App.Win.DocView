namespace DocView.Presentation.Core;

/// <summary>Намерение выбора внешнего сотрудника, отделённое от локального встроенного справочника недавних элементов.</summary>
/// <remarks>The source ordinary list and From→To blocks pass different web parameters. The transport adapter
/// must preserve that purpose and explicitly simulate unavailable production behavior, not infer active eligibility.</remarks>
public sealed record SearchEmployeeChooserRequest(string Query, bool MessageParties, bool SecondList);
