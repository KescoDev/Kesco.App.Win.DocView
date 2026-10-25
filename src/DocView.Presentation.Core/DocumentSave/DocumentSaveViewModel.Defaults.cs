using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Owns source settings/template loading and the explicit requisites-to-archive transition.</summary>
public sealed partial class DocumentSaveViewModel
{
    private readonly DocumentSaveDialogServices defaults;
    private DocumentCreationTypeOptions? reviewedType;
    private ImmutableArray<DocumentPropertyIssue> acceptedWarnings = [];

    /// <summary>Initialization completed; missing native preferences remain absent instead of guessed.</summary>
    public bool DefaultsLoaded { get; private set; }
    /// <summary>Current type options for the captured selection; a changed type invalidates this snapshot.</summary>
    public DocumentCreationTypeOptions? TypeOptions { get; private set; }
    /// <summary>Requisites were explicitly reviewed; archive options may change without reapplying protection defaults.</summary>
    public bool RequisitesAccepted { get; private set; }
    /// <summary>Whether type/name/number/date/person controls may accept user changes.</summary>
    public bool CanEditRequisites => CanEdit && !RequisitesAccepted;
    /// <summary>Private bounded Similar metadata for this reviewed candidate; never a chosen or authorized target.</summary>
    public DocumentCreationSimilarSnapshot? SimilarResults { get; private set; }
    /// <summary>Captured original similarity choice for the next explicit lookup.</summary>
    public SimilarDocumentMode SimilarMode { get; private set; } = SimilarDocumentMode.TypeDefault;
    /// <summary>Loads original preferences once and applies the captured session template to detached input.</summary>
    public AsyncUiCommand LoadDefaultsCommand { get; }
    /// <summary>Refreshes only the currently selected type's options, without changing protection or raw text.</summary>
    public AsyncUiCommand RefreshTypeCommand { get; }
    /// <summary>Owns current defaults/review/confirmation before entering the archive-options page.</summary>
    public AsyncUiCommand ReviewRequisitesCommand { get; }
    /// <summary>Reads original Similar metadata; stand composition has no native matcher or fabricated fallback.</summary>
    public AsyncUiCommand FindSimilarCommand { get; }

    /// <summary>Returns to requisites explicitly; previous warning acceptance and Similar metadata are discarded.</summary>
    public void ReturnToRequisites()
    { if (!CanEdit) return; ClearRequisites(); Changed(); }

    /// <summary>Preserves the source second-page protection choice without repeating type default application.</summary>
    public void UpdateProtection(bool value)
    {
        if (!CanEdit || !RequisitesAccepted) return;
        Input = Input with { Values = Input.Values with { Protected = value } }; SimilarResults = null; Changed();
    }

    /// <summary>Preserves raw second-page description without reopening or implicitly approving changed requisites.</summary>
    /// <remarks>Source AddDBDocDialog enables description after its requisites transition. Save still reviews
    /// this updated detached candidate against current facts and the exact warning list before dispatch.
    /// No text normalization, file/provider operation or template persistence occurs here.</remarks>
    public void UpdateDescription(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!CanEdit || !RequisitesAccepted) return;
        Input = Input with { Values = Input.Values with { Description = value } }; SimilarResults = null; Changed();
    }

    /// <summary>Captures a new Similar mode and invalidates prior rows before any next lookup.</summary>
    public void ChooseSimilarMode(SimilarDocumentMode value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (!CanEdit) return; SimilarMode = value; SimilarResults = null; Changed();
    }

    /// <summary>Loads source settings on dialog entry; failure leaves initialization retryable and input untouched.</summary>
    private async Task LoadDefaultsAsync(CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(1));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        Set(DocumentSaveDialogState.LoadingDefaults, "Загрузка параметров сохранения…");
        try
        {
            var preferences = defaults.Preferences is null ? null : await defaults.Preferences.LoadAsync(actorId, request.Token);
            var input = defaults.Template is null ? Input : defaults.Template.Apply(Input);
            if (defaults.AcquiredFaxSource is { } acquisition)
                input = DocumentFaxSaveDefaults.Apply(acquisition.Capture, input);
            var type = input.Values.TypeId <= 0 ? null : await defaults.Types.ReadAsync(actorId, input.Values.TypeId, request.Token);
            var choices = preferences?.ForDialog(defaults.MessageRequired) ?? defaults.StandChoices;
            request.Token.ThrowIfCancellationRequested();
            Input = input; TypeOptions = type;
            PostSave = choices is null ? null : new(choices, defaults.Template is not null, false, false, false);
            DefaultsLoaded = true;
            Set(DocumentSaveDialogState.Editing, HasSource ? "Файл выбран. Заполните реквизиты документа." : "Выберите файл и заполните реквизиты документа.");
        }
        catch (OperationCanceledException) { Set(DocumentSaveDialogState.Editing, "Загрузка параметров отменена."); }
        catch (Exception error) { Failure(error); Set(DocumentSaveDialogState.Editing, "Не удалось загрузить параметры сохранения."); }
        finally { active = null; Changed(); }
    }

    private async Task RefreshTypeAsync(CancellationToken token)
    {
        int typeId = Input.Values.TypeId;
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        Set(DocumentSaveDialogState.LoadingDefaults, "Загрузка типа документа…"); TypeOptions = null;
        try
        {
            var type = await defaults.Types.ReadAsync(actorId, typeId, request.Token);
            request.Token.ThrowIfCancellationRequested(); TypeOptions = type;
            Set(DocumentSaveDialogState.Editing, type is null ? "Тип документа недоступен." : "Проверьте реквизиты документа.");
        }
        catch (OperationCanceledException) { Set(DocumentSaveDialogState.Editing, "Загрузка типа отменена."); }
        catch (Exception error) { Failure(error); Set(DocumentSaveDialogState.Editing, "Не удалось загрузить тип документа."); }
        finally { active = null; Changed(); }
    }

    /// <summary>Applies current source defaults exactly at the requisites transition, retaining raw strings and exact accepted warnings.</summary>
    private async Task ReviewRequisitesAsync(CancellationToken token)
    {
        var input = Input; Guid operation = Guid.NewGuid();
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        Set(DocumentSaveDialogState.Reviewing, "Проверка реквизитов…"); ClearRequisites();
        try
        {
            if (input.Values.TypeId <= 0) { Set(DocumentSaveDialogState.Editing, "Выберите тип документа."); return; }
            var type = await defaults.Types.ReadAsync(actorId, input.Values.TypeId, request.Token);
            if (type is null) { Set(DocumentSaveDialogState.Editing, "Тип документа недоступен."); return; }
            var detached = type.ApplyForRequisitesReview(input);
            var candidate = await review.ReviewAsync(operation, actorId, detached, request.Token);
            if (candidate is null) { Set(DocumentSaveDialogState.Editing, "Тип документа или выбранные лица недоступны."); return; }
            if (!candidate.Validation.IsValid) { Set(DocumentSaveDialogState.Editing, Blocking(candidate.Validation.Errors)); return; }
            var warnings = candidate.Validation.Confirmations;
            if (warnings.Contains(DocumentPropertyIssue.MissingNumber))
            { Set(DocumentSaveDialogState.Editing, "Заполните номер или выберите «Без номера»."); return; }
            if (!warnings.IsEmpty)
            {
                Set(DocumentSaveDialogState.Confirming, "Подтвердите реквизиты документа.");
                if (!await interaction.ConfirmAsync(warnings, request.Token))
                { Set(DocumentSaveDialogState.Editing, "Проверка реквизитов отменена."); return; }
            }
            var current = await review.RecheckAsync(candidate, warnings, request.Token);
            var currentType = await defaults.Types.ReadAsync(actorId, input.Values.TypeId, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (!current.IsApproved || currentType != type)
            { Set(DocumentSaveDialogState.Editing, "Условия изменились. Проверьте реквизиты ещё раз."); return; }
            Input = detached; TypeOptions = reviewedType = type; acceptedWarnings = warnings; RequisitesAccepted = true;
            Set(DocumentSaveDialogState.Editing, "Проверьте параметры изображения и сохраните документ.");
        }
        catch (OperationCanceledException) { Set(DocumentSaveDialogState.Editing, "Проверка реквизитов отменена."); }
        catch (Exception error) { Failure(error); Set(DocumentSaveDialogState.Editing, "Не удалось проверить реквизиты."); }
        finally { active = null; Changed(); }
    }

    /// <summary>Reads Similar for a fresh structurally valid candidate; input is frozen until the owned lookup completes.</summary>
    private async Task FindSimilarAsync(CancellationToken token)
    {
        if (defaults.Similar is not { } service) return;
        var input = Input; var mode = SimilarMode; SimilarResults = null;
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(1));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        Set(DocumentSaveDialogState.FindingSimilar, "Поиск похожих документов…");
        try
        {
            var candidate = await review.ReviewAsync(Guid.NewGuid(), actorId, input, request.Token);
            if (candidate is null || !candidate.Validation.IsValid)
            { ClearRequisites(); Set(DocumentSaveDialogState.Editing, "Проверьте реквизиты ещё раз."); return; }
            var result = await service.ReadAsync(candidate, mode, request.Token);
            request.Token.ThrowIfCancellationRequested(); SimilarResults = result;
            Set(DocumentSaveDialogState.Editing, result is null ? "Поиск похожих документов недоступен." : "Поиск похожих документов завершён.");
        }
        catch (OperationCanceledException) { Set(DocumentSaveDialogState.Editing, "Поиск похожих документов отменён."); }
        catch (DocumentSaveOperationException error) when (error.Issue == DocumentSaveIssue.CriteriaCapacityExceeded)
        { Set(DocumentSaveDialogState.Editing, "Слишком много условий для поиска похожих документов."); }
        catch (Exception error) { Failure(error); Set(DocumentSaveDialogState.Editing, "Не удалось найти похожие документы."); }
        finally { active = null; Changed(); }
    }

    private void ClearRequisites()
    { RequisitesAccepted = false; reviewedType = null; acceptedWarnings = []; SimilarResults = null; }
}
