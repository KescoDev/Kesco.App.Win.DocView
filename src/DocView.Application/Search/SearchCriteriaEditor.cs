using DocView.Domain;

namespace DocView.Application;

/// <summary>Один неизменный исходный плоский параметр XML для переносимого редактора критериев.</summary>
/// <param name="Index">Zero-based position, valid only for the exact XML snapshot it came from.</param>
/// <param name="Name">Legacy contract name; unknown names remain visible and removable explicitly.</param>
/// <param name="Attributes">Owned read-only original attributes, including unrecognized metadata.</param>
/// <param name="Fixed">Legacy fixed=true prevents editing/removal/clear without changing external restrictions.</param>
public sealed record SearchEditorOption(int Index, string Name, IReadOnlyDictionary<string, string> Attributes, bool Fixed);

/// <summary>Ограниченные исходные снимки и параметры; открытие редактора не нормализует и не выполняет XML.</summary>
public sealed record SearchEditorDocument(string Xml, IReadOnlyList<SearchEditorOption> Options)
{
    /// <summary>Исходные метаданные корня, включая groupIndex; отображение выбора при открытии не нормализует сохранённый XML.</summary>
    public IReadOnlyDictionary<string, string> RootAttributes { get; init; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>());
}

/// <summary>Результат выбора с точным неизменным исходником при конфликте или отсутствии изменений; не сохраняет данные.</summary>
public sealed record SearchEditorSelection(SearchEditorDocument Document, SearchSelectionProblem Problem, string? ProblemCondition);

/// <summary>Чистая граница редактирования XML для редактора MVVM с очередью, без хранения и зависимости от интерфейса.</summary>
/// <remarks>Each call owns its temporary XML tree. Preserve unknown options/attributes and fixed restrictions.
/// Parsing/serialization is bounded; the caller schedules CPU work and awaits it. Returned XML is a draft,
/// never permission to skip invalid criteria or execute an unrestricted search.</remarks>
public interface ISearchCriteriaEditor
{
    /// <summary>Читает безопасную плоскую оболочку Options без исправления и изменения исходного текста.</summary>
    SearchEditorDocument Read(string xml);
    /// <summary>Меняет только явный выбор категории 0–7, сохраняя постоянные условия и остальные метаданные корня.</summary>
    SearchEditorDocument SelectCategory(string xml, int categoryId);
    /// <summary>Применяет весь проверенный переход флажка, включая зависимости и Separate, либо возвращает исходник неизменным.</summary>
    /// <remarks>Fixed nodes are protected for all dependent mutations. Unknown options and root metadata survive.
    /// Activating a criterion precedes its child editor; cancelling that child does not undo activation.</remarks>
    SearchEditorSelection SetSelected(string xml, string name, bool selected);
    /// <summary>Добавляет параметр либо меняет только переданные атрибуты одной непостоянной исходной позиции.</summary>
    SearchEditorDocument Apply(string xml, int? index, string name, IReadOnlyDictionary<string, string> attributes);
    /// <summary>Явно удаляет один непостоянный параметр; неизвестные параметры удаляются только этим явным действием.</summary>
    SearchEditorDocument Remove(string xml, int index);
    /// <summary>Очищает редактируемые критерии, сохраняя все постоянные ограничения и исходные атрибуты.</summary>
    SearchEditorDocument Clear(string xml);
}
