using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Queued editable criterion snapshots; all XML manipulation belongs to the pure Application port.</summary>
public sealed partial class FoundSearchController
{
    private SearchEditorDocument? editorDocument;
    private int editorRevision;
    /// <summary>Whether a pure editor adapter is supplied by composition.</summary>
    public bool SupportsCriteriaEditor => criteriaEditor is not null;
    /// <summary>Current editor snapshot, null after raw XML changes or a failed load.</summary>
    public SearchEditorDocument? CriteriaDocument => editorDocument;
    /// <summary>Safe editor validation/status without provider details.</summary>
    public string CriteriaStatus { get; private set; } = "Загрузите условия для редактирования.";
    /// <summary>Operator identity for new MyOption fields only, never a persistence authorization grant.</summary>
    public int? EditorOperatorId { get; private set; }
    /// <summary>MainWindow supplies its resolved current operator; loading old XML never substitutes an explicit employee.</summary>
    public void SetEditorOperator(int? employeeId)
    {
        if (employeeId is <= 0) throw new ArgumentOutOfRangeException(nameof(employeeId));
        EditorOperatorId = employeeId;
    }
    /// <summary>Raw XML edits invalidate position snapshots and all pending search/saved-query confirmations.</summary>
    public void InvalidateCriteriaEditor()
    { editorRevision++; editorDocument = null; InvalidateXmlReview(); InvalidateSavedConfirmation(); Changed(); }
    /// <summary>Reads one bounded original envelope off the UI thread on the sole owned command task.</summary>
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
    /// <summary>Patches only fields declared by the audited descriptor; exact XML and index are captured before queuing.</summary>
    public Task ApplyCriterionAsync(int? index, string name, IReadOnlyDictionary<string, string> attributes)
    {
        var descriptor = SearchCriterionCatalog.Find(name);
        if (descriptor is null || attributes.Keys.Any(key => descriptor.Fields.All(field => field.Attribute != key)))
        { CriteriaStatus = "Неизвестный тип или поле условия."; Changed(); return Task.CompletedTask; }
        var captured = attributes.ToDictionary(x => x.Key, x => x.Value);
        return EditCriteriaAsync(xml => criteriaEditor!.Apply(xml, index, name, captured));
    }
    /// <summary>Captures an explicit source checkbox action on the sole owned queue; conflicts never publish partial XML.</summary>
    /// <remarks>Opening/import does not call this method. A later raw edit invalidates the captured revision.
    /// Source compound entries have no field editor; their dependencies become summary links after activation.</remarks>
    public Task SelectCriterionAsync(string name, bool selected)
    {
        if (SearchSourceCatalog.Find(name) is null)
        { CriteriaStatus = "Неизвестный тип условия."; Changed(); return Task.CompletedTask; }
        return EditCriteriaAsync(xml =>
        {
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
            return result.Document;
        });
    }
    /// <summary>Explicitly removes only the selected editable condition, including an unknown condition.</summary>
    public Task RemoveCriterionAsync(int index) => EditCriteriaAsync(xml => criteriaEditor!.Remove(xml, index));
    /// <summary>Preserves fixed legacy restrictions while clearing ordinary editable conditions.</summary>
    public Task ClearCriteriaAsync() => EditCriteriaAsync(xml => criteriaEditor!.Clear(xml));
    /// <summary>Serializes pure draft edits with search; no DB writes, omission authorization or hidden automatic execution.</summary>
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
