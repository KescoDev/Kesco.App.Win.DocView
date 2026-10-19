using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Отдельный идентификатор дочернего редактора связан с точным исходным XML; отмена не требует отката.</summary>
/// <remarks>A later parent edit invalidates this token even if another condition occupies the same index.</remarks>
public sealed record SearchCriterionEditSession(string OriginalXml, SearchEditorOption Option);

/// <summary>Редактируемые снимки условий в очереди; все операции XML принадлежат чистому порту Application.</summary>
public sealed partial class FoundSearchViewModel
{
    private SearchEditorDocument? editorDocument;
    private int editorRevision;
    /// <summary>Признак предоставления чистого адаптера редактора композицией.</summary>
    public bool SupportsCriteriaEditor => criteriaEditor is not null;
    /// <summary>Текущий снимок редактора; null после правок исходного XML или ошибки загрузки.</summary>
    public SearchEditorDocument? CriteriaDocument => editorDocument;
    /// <summary>Исходная категория для отображения; неверные или отсутствующие метаданные корня меняют только вид без переписывания XML.</summary>
    public int CriteriaCategory => int.TryParse(editorDocument?.RootAttributes.GetValueOrDefault("groupIndex"), out int value) && value is >= 0 and <= 7 ? value : 0;
    /// <summary>Явная навигация вкладок сохраняет только groupIndex в той же последовательной очереди редактора.</summary>
    public Task SelectCategoryAsync(int categoryId) => EditCriteriaAsync(xml => criteriaEditor!.SelectCategory(xml, categoryId));
    /// <summary>Фиксирует изменяемый параметр собственного дочернего окна; XML не меняется до OK.</summary>
    public SearchCriterionEditSession? BeginCriterionEdit(int index)
    {
        if (IsBusy || editorDocument is null) return null;
        var option = editorDocument.Options.FirstOrDefault(x => x.Index == index);
        return option is null || option.Fixed ? null : new(editorDocument.Xml, option);
    }
    /// <summary>Применяет OK дочернего окна только к точному зафиксированному черновику; посторонние правки родителя не пересчитывают позиционные поля.</summary>
    public Task CompleteCriterionEditAsync(SearchCriterionEditSession session, IReadOnlyDictionary<string, string> attributes)
    {
        if (editorDocument?.Xml != session.OriginalXml)
        { CriteriaStatus = "Условия изменились. Откройте редактор условия заново."; Changed(); return Task.CompletedTask; }
        return ApplyCriterionAsync(session.Option.Index, session.Option.Name, attributes);
    }
    /// <summary>Безопасная проверка и состояние редактора без подробностей поставщика.</summary>
    public string CriteriaStatus { get; private set; } = "Загрузите условия для редактирования.";
    /// <summary>Идентификатор оператора только для новых полей MyOption, не разрешение сохранения.</summary>
    public int? EditorOperatorId { get; private set; }
    /// <summary>MainWindow передаёт определённого текущего оператора; загрузка старого XML не заменяет явно заданного сотрудника.</summary>
    public void SetEditorOperator(int? employeeId)
    {
        if (employeeId is <= 0) throw new ArgumentOutOfRangeException(nameof(employeeId));
        EditorOperatorId = employeeId;
    }
    /// <summary>Правки исходного XML делают недействительными позиционные снимки и все ожидающие подтверждения поиска и сохранённого запроса.</summary>
    public void InvalidateCriteriaEditor()
    { editorRevision++; editorDocument = null; InvalidateXmlReview(); InvalidateSavedConfirmation(); Changed(); }
    /// <summary>Читает один ограниченный исходный пакет вне потока интерфейса в единственной собственной задаче команды.</summary>
    public Task LoadCriteriaAsync(string xml)
    {
        if (IsBusy || disposed || criteriaEditor is null) return Task.CompletedTask;
        int revision = editorRevision;
        return Submit(async token =>
        {
            try
            {
                var parsed = await Task.Run(() => criteriaEditor.Read(xml), token);
                token.ThrowIfCancellationRequested(); if (revision != editorRevision) return;
                editorDocument = parsed; CriteriaStatus = $"Условий: {parsed.Options.Count}. Фиксированные условия защищены от изменений.";
            }
            catch (ArgumentException error) { editorDocument = null; CriteriaStatus = error.Message; }
        });
    }
    /// <summary>Меняет только поля проверенного описания; точные XML и индекс фиксируются до постановки в очередь.</summary>
    public Task ApplyCriterionAsync(int? index, string name, IReadOnlyDictionary<string, string> attributes)
    {
        var descriptor = SearchCriterionCatalog.Find(name);
        if (descriptor is null || attributes.Keys.Any(key => descriptor.Fields.All(field => field.Attribute != key)))
        { CriteriaStatus = "Неизвестный тип или поле условия."; Changed(); return Task.CompletedTask; }
        var captured = attributes.ToDictionary(x => x.Key, x => x.Value);
        return EditCriteriaAsync(xml => criteriaEditor!.Apply(xml, index, name, captured));
    }
    /// <summary>Фиксирует явное действие исходного флажка в единственной собственной очереди; конфликты не публикуют частичный XML.</summary>
    /// <remarks>Opening/import does not call this method. A later raw edit invalidates the captured revision.
    /// Source compound entries have no field editor; their dependencies become summary links after activation.</remarks>
    public Task SelectCriterionAsync(string name, bool selected)
    {
        if (SearchSourceCatalog.Find(name) is null)
        { CriteriaStatus = "Неизвестный тип условия."; Changed(); return Task.CompletedTask; }
        int? operatorId = EditorOperatorId;
        return EditCriteriaAsync(xml =>
        {
            int previousCount = criteriaEditor!.Read(xml).Options.Count;
            var result = criteriaEditor!.SetSelected(xml, name, selected);
            if (result.Problem != SearchSelectionProblem.None)
            {
                string caption = SearchSourceCatalog.Find(result.ProblemCondition ?? "")?.Caption ?? result.ProblemCondition ?? "";
                throw new ArgumentException(result.Problem switch
                {
                    SearchSelectionProblem.Fixed => "Фиксированное условие защищено: " + caption,
                    SearchSelectionProblem.Capacity => "Редактор поддерживает не более 128 условий.",
                    _ => "Конфликт условий: " + caption
                });
            }
            var candidate = result.Document;
            if (!selected || candidate.Xml == xml) return candidate;
            // Значения по умолчанию получают только вновь включённые параметры. Импортированные явные сотрудники и значения не меняются.
            foreach (var option in candidate.Options.Where(x => x.Index >= previousCount).ToArray())
            {
                var descriptor = SearchCriterionCatalog.Find(option.Name);
                if (descriptor is null) continue;
                var defaults = descriptor.Fields.Where(field => !option.Attributes.ContainsKey(field.Attribute))
                    .ToDictionary(field => field.Attribute, field => field.CurrentOperator ?
                        operatorId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "" : field.Default);
                if (option.Name == "ВРаботе" && operatorId is { } id) defaults["value"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var populated = defaults.Where(x => x.Value.Length > 0).ToDictionary(x => x.Key, x => x.Value);
                if (populated.Count > 0) candidate = criteriaEditor.Apply(candidate.Xml, option.Index, option.Name, populated);
            }
            return candidate;
        });
    }
    /// <summary>Явно удаляет только выделенное редактируемое условие, включая неизвестное.</summary>
    public Task RemoveCriterionAsync(int index) => EditCriteriaAsync(xml => criteriaEditor!.Remove(xml, index));
    /// <summary>Сохраняет фиксированные ограничения прежнего приложения при очистке обычных редактируемых условий.</summary>
    public Task ClearCriteriaAsync() => EditCriteriaAsync(xml => criteriaEditor!.Clear(xml));
    /// <summary>Последовательно выполняет чистые правки черновика и поиск без записи в БД, разрешения пропусков и скрытого автоматического выполнения.</summary>
    private Task EditCriteriaAsync(Func<string, SearchEditorDocument> edit)
    {
        if (IsBusy || disposed || criteriaEditor is null || editorDocument is null) return Task.CompletedTask;
        string source = editorDocument.Xml; int revision = editorRevision;
        return Submit(async token =>
        {
            try
            {
                var candidate = await Task.Run(() => edit(source), token);
                token.ThrowIfCancellationRequested(); if (revision != editorRevision) return;
                if (candidate.Xml == source) { CriteriaStatus = "Условия не изменены."; return; }
                editorDocument = candidate; editorRevision++; InvalidateXmlReview(); InvalidateSavedConfirmation();
                CriteriaStatus = "Условия изменены. Перед поиском они будут проверены.";
            }
            catch (ArgumentException error) { CriteriaStatus = error.Message; }
        });
    }
}
