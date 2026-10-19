using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Ограниченные отображаемые названия; имена используются только интерфейсом, не журналируются и не считаются подтверждением прав.</summary>
public sealed record DocumentPropertyLabels(string TypeCaption, string CreatorCaption, string EditorCaption);

/// <summary>Независимый от среды собственный порт выбора и навигации; значения возвращаются только после фактического закрытия окна выбора.</summary>
public interface IDocumentPropertySelectionInteraction
{
    /// <summary>Выбирает один тип из справочника, не предоставляя прав редактирования.</summary>
    Task<LookupEntry?> ChooseTypeAsync(int typeId, CancellationToken token);
    /// <summary>Возвращает только отдельные редактируемые записи лиц; производные роли и роли подписи остаются у процесса свойств.</summary>
    Task<ImmutableArray<int>?> ChoosePersonsAsync(ImmutableArray<int> currentIds, CancellationToken token);
    /// <summary>Открывает список прав для чтения с проверкой происхождения и закрывает его при отмене.</summary>
    Task ShowRightsAsync(DocumentReadContext context, int documentId, CancellationToken token);
    /// <summary>Открывает документ обычным процессом с независимой проверкой прав.</summary>
    Task OpenDocumentAsync(DocumentReadContext context, int documentId, CancellationToken token);
    /// <summary>Разрешает не более одного типа и двух имён сотрудников аудита без чтения всего справочника и неявной записи недавнего использования.</summary>
    Task<DocumentPropertyLabels> ReadLabelsAsync(DocumentPropertySnapshot original, int typeId, CancellationToken token);
    /// <summary>Показывает зафиксированные локальные данные аудита до фактического закрытия; false явно означает недоступность функции вмещающего приложения.</summary>
    /// <remarks>Cancellation dismisses the owned card and waits closure. No employee/profile/directory query is authorized by this port.</remarks>
    Task<bool> ShowAuditAsync(DocumentPropertyAuditCard card, CancellationToken token) => Task.FromResult(false);
}

/// <summary>Команды выбора и отображения редактора свойств с независимым состоянием и временем жизни в MVVM.</summary>
public sealed partial class DocumentPropertiesViewModel
{
    private bool selecting;
    /// <summary>Разбор ввода средой завершился ошибкой; прежняя допустимая дата не может молча сохраниться за неверным текстом.</summary>
    public bool DateInputError { get; private set; }
    /// <summary>Видимое название типа с безопасной заменой идентификатором до завершения ограниченного поиска имени.</summary>
    public string TypeCaption { get; private set; } = "";
    /// <summary>Отображаемое имя исходного создателя, не редактируемое поле аудита.</summary>
    public string CreatorCaption { get; private set; } = "";
    /// <summary>Отображаемое имя исходного редактора, не редактируемое поле аудита.</summary>
    public string EditorCaption { get; private set; } = "";
    /// <summary>Доступность выбора типа.</summary>
    public bool CanEditType => CanEdit(DocumentPropertyFields.Type);
    /// <summary>Доступность флажка собственного названия.</summary>
    public bool CanChooseCustomName => CanEdit(DocumentPropertyFields.Name);
    /// <summary>Доступность ввода собственного названия с учётом явного флажка.</summary>
    public bool CanEditName => CanChooseCustomName && UseCustomName;
    /// <summary>Доступность флажка номера.</summary>
    public bool CanChooseNoNumber => CanEdit(DocumentPropertyFields.Number);
    /// <summary>Доступность текста номера с исключением явного выбора отсутствия номера.</summary>
    public bool CanEditNumber => CanChooseNoNumber && !NoNumber;
    /// <summary>Доступность элемента даты.</summary>
    public bool CanEditDate => CanEdit(DocumentPropertyFields.Date);
    /// <summary>Доступность флажка защиты.</summary>
    public bool CanEditProtection => CanEdit(DocumentPropertyFields.Protection);
    /// <summary>Доступность ввода описания.</summary>
    public bool CanEditDescription => CanEdit(DocumentPropertyFields.Description);
    /// <summary>Один явный выбор типа с отдельными входными данными на время ожидания собственного окна.</summary>
    public AsyncUiCommand ChooseTypeCommand { get; private set; } = null!;
    /// <summary>Один явный выбор редактируемого лица; отмена сохраняет текущий черновик.</summary>
    public AsyncUiCommand ChoosePersonsCommand { get; private set; } = null!;
    /// <summary>Список прав только для чтения без записи разрешений и получателей.</summary>
    public AsyncUiCommand ShowRightsCommand { get; private set; } = null!;
    /// <summary>Открывает текущий документ в отдельном окне просмотра.</summary>
    public AsyncUiCommand OpenDocumentCommand { get; private set; } = null!;
    /// <summary>Загружает видимые названия типа и аудита без сохранения свойств и чтения всех сотрудников.</summary>
    public AsyncUiCommand LoadLabelsCommand { get; private set; } = null!;
    /// <summary>Открывает зафиксированные локальные данные аудита исходного создателя без чтения профиля и записи метаданных.</summary>
    public AsyncUiCommand CreatorCardCommand { get; private set; } = null!;
    /// <summary>Открывает зафиксированные локальные данные аудита исходного редактора с общим временем жизни выбора свойства.</summary>
    public AsyncUiCommand EditorCardCommand { get; private set; } = null!;

    /// <summary>Представление сообщает только корректность разбора даты; деловые правила даты, диапазона и подтверждения остаются в Domain/Application.</summary>
    public void SetDateInputError(bool invalid)
    {
        if (!CanEditDate) return; DateInputError = invalid;
        if (invalid) Status = "Введите корректную дату документа."; Changed();
    }
    private void InitializeSelections(IDocumentPropertySelectionInteraction? selection)
    {
        async Task Select(Func<CancellationToken, Task> action, CancellationToken token)
        { selecting = true; Changed(); try { await action(token); } finally { selecting = false; Changed(); } }
        ChooseTypeCommand = new((_, token) => Select(async ct =>
        {
            var choice = await selection!.ChooseTypeAsync(TypeId, ct); ct.ThrowIfCancellationRequested();
            // Ввод заблокирован, пока эта форма выбора активна; применяем обычными защищёнными методами установки.
            if (choice is not null)
            { Change(DocumentPropertyFields.Type, x => x with { Values = x.Values with { TypeId = choice.Id } }, selectionCommit: true); TypeCaption = choice.Caption; }
        }, token), logger, _ => selection is not null && CanEditType);
        ChoosePersonsCommand = new((_, token) => Select(async ct =>
        {
            var choice = await selection!.ChoosePersonsAsync(EditablePersonIds, ct); ct.ThrowIfCancellationRequested();
            if (choice is { } ids) Change(DocumentPropertyFields.Persons, x => x with { EditablePersonIds = ids }, selectionCommit: true);
        }, token), logger, _ => selection is not null && CanEdit(DocumentPropertyFields.Persons));
        ShowRightsCommand = new((_, token) => Select(ct => selection!.ShowRightsAsync(Context, DocumentId, ct), token), logger,
            _ => selection is not null && !stopping && !IsBusy && Original is not null);
        OpenDocumentCommand = new((_, token) => selection!.OpenDocumentAsync(Context, DocumentId, token), logger,
            _ => selection is not null && !stopping && !IsBusy && Original is not null);
        LoadLabelsCommand = new((_, token) => Select(async ct =>
        {
            var original = Original!; int capturedType = TypeId;
            var labels = await selection!.ReadLabelsAsync(original, capturedType, ct); ct.ThrowIfCancellationRequested();
            if (ReferenceEquals(original, Original) && TypeId == capturedType)
            { TypeCaption = labels.TypeCaption; CreatorCaption = labels.CreatorCaption; EditorCaption = labels.EditorCaption; }
        }, token), logger, _ => selection is not null && !stopping && !IsBusy && Original is not null);
        AsyncUiCommand Card(bool creator) => new((_, token) => Select(async ct =>
        {
            var original = Original!;
            int employeeId = creator ? original.SavedBy : original.ModifiedBy;
            string caption = creator ? CreatorCaption : EditorCaption;
            var card = new DocumentPropertyAuditCard(DocumentId, employeeId,
                string.IsNullOrWhiteSpace(caption) ? $"#{employeeId}" : caption, creator,
                creator ? original.SavedAt : original.ModifiedAt);
            bool displayed = await selection!.ShowAuditAsync(card, ct); ct.ThrowIfCancellationRequested();
            if (!displayed && !stopping) Status = "Локальная карточка недоступна. Внешний профиль не подключён.";
        }, token), logger, _ => selection is not null && !stopping && !IsBusy && Original is { } original &&
            (creator ? original.SavedBy : original.ModifiedBy) > 0);
        CreatorCardCommand = Card(true); EditorCardCommand = Card(false);
    }
}
