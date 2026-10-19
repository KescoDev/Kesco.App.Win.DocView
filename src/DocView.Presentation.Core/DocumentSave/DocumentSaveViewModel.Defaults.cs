using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Владеет загрузкой исходных настроек и шаблона и явным переходом от реквизитов к архиву.</summary>
public sealed partial class DocumentSaveViewModel
{
    private readonly DocumentSaveDialogServices defaults;
    private DocumentCreationTypeOptions? reviewedType;
    private ImmutableArray<DocumentPropertyIssue> acceptedWarnings = [];

    /// <summary>Инициализация завершена; отсутствующие настройки собственного механизма не подменяются предположениями.</summary>
    public bool DefaultsLoaded { get; private set; }
    /// <summary>Текущие настройки типа зафиксированного выбора; смена типа делает этот снимок недействительным.</summary>
    public DocumentCreationTypeOptions? TypeOptions { get; private set; }
    /// <summary>Реквизиты явно проверены; настройки архива можно менять без повторного применения исходных настроек защиты.</summary>
    public bool RequisitesAccepted { get; private set; }
    /// <summary>Указывает возможность пользовательского изменения типа, имени, номера, даты и лиц.</summary>
    public bool CanEditRequisites => CanEdit && !RequisitesAccepted;
    /// <summary>Закрытые ограниченные метаданные Similar проверенного кандидата; никогда не выбранная или разрешённая цель.</summary>
    public DocumentCreationSimilarSnapshot? SimilarResults { get; private set; }
    /// <summary>Зафиксированный исходный вариант поиска похожих документов для следующего явного запроса.</summary>
    public SimilarDocumentMode SimilarMode { get; private set; } = SimilarDocumentMode.TypeDefault;
    /// <summary>Однократно загружает исходные настройки и применяет зафиксированный шаблон сеанса к отдельному вводу.</summary>
    public AsyncUiCommand LoadDefaultsCommand { get; }
    /// <summary>Обновляет только настройки текущего выбранного типа без изменения защиты и исходного текста.</summary>
    public AsyncUiCommand RefreshTypeCommand { get; }
    /// <summary>Владеет текущими исходными настройками, проверкой и подтверждением до перехода на страницу настроек архива.</summary>
    public AsyncUiCommand ReviewRequisitesCommand { get; }
    /// <summary>Читает исходные метаданные Similar; композиция стенда не содержит собственного поиска совпадений или вымышленных запасных результатов.</summary>
    public AsyncUiCommand FindSimilarCommand { get; }

    /// <summary>Явно возвращается к реквизитам; прежнее принятие предупреждений и метаданные Similar отбрасываются.</summary>
    public void ReturnToRequisites()
    { if (!CanEdit) return; ClearRequisites(); Changed(); }

    /// <summary>Сохраняет исходный выбор защиты второй страницы без повторного применения исходных настроек типа.</summary>
    public void UpdateProtection(bool value)
    {
        if (!CanEdit || !RequisitesAccepted) return;
        Input = Input with { Values = Input.Values with { Protected = value } }; SimilarResults = null; Changed();
    }

    /// <summary>Сохраняет исходное описание второй страницы без повторного открытия или неявного одобрения изменённых реквизитов.</summary>
    /// <remarks>Source AddDBDocDialog enables description after its requisites transition. Save still reviews
    /// this updated detached candidate against current facts and the exact warning list before dispatch.
    /// No text normalization, file/provider operation or template persistence occurs here.</remarks>
    public void UpdateDescription(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!CanEdit || !RequisitesAccepted) return;
        Input = Input with { Values = Input.Values with { Description = value } }; SimilarResults = null; Changed();
    }

    /// <summary>Фиксирует новый режим Similar и делает прежние строки недействительными до следующего поиска.</summary>
    public void ChooseSimilarMode(SimilarDocumentMode value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (!CanEdit) return; SimilarMode = value; SimilarResults = null; Changed();
    }

    /// <summary>Загружает исходные настройки при входе в диалог; ошибка позволяет повторить инициализацию и оставляет ввод нетронутым.</summary>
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
            Set(DocumentSaveDialogState.Editing, "Выберите файл и заполните реквизиты документа.");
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

    /// <summary>Применяет текущие исходные значения точно при переходе реквизитов, сохраняя исходные строки и точно принятые предупреждения.</summary>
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

    /// <summary>Читает Similar для свежего структурно допустимого кандидата; ввод блокируется до завершения принадлежащего модели поиска.</summary>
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
