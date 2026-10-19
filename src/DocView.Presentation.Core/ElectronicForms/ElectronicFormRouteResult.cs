using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Наблюдаемый результат маршрута, независимый от видимости окна и сохранения серверной формы.</summary>
public enum ElectronicFormRouteState
{
    /// <summary>Завершённого запроса нет.</summary>
    Pending,
    /// <summary>Фактическая настроенная навигация редактора завершена; сохранение не подразумевается.</summary>
    EditorOpened,
    /// <summary>Новая разрешённая сохранённая форма выбрана в своём зафиксированном просмотре.</summary>
    SelectedPersisted,
    /// <summary>Текущее разрешённое окно выбора требует явного выделения.</summary>
    ChoiceRequired,
    /// <summary>В текущих полномочиях документа или договора отказано.</summary>
    Denied,
    /// <summary>Зафиксированные сведения изменились.</summary>
    Conflict,
    /// <summary>Договор или разрешённый настроенный маршрут отсутствует.</summary>
    Unavailable,
    /// <summary>Вызывающий или собственное окно отменили маршрут.</summary>
    Cancelled,
    /// <summary>Истёк конечный срок инициализации.</summary>
    TimedOut,
    /// <summary>Ошибка маршрута или собственного браузера; подтверждение сохранения не затронуто.</summary>
    Failed
}

/// <summary>Типизированное завершённое наблюдение маршрута; открытие редактора не становится подтверждением сохранённой формы.</summary>
public sealed record ElectronicFormRouteResult(ElectronicFormRouteState State)
{
    /// <summary>Маршрут успешно инициализирован, возможно ожидает явного выбора договора.</summary>
    public bool Accepted => State is ElectronicFormRouteState.EditorOpened or ElectronicFormRouteState.SelectedPersisted or ElectronicFormRouteState.ChoiceRequired;
    /// <summary>Этот факт подтверждается только новым чтением или выбором сохранённой формы.</summary>
    public bool PersistedFormConfirmed => State == ElectronicFormRouteState.SelectedPersisted;
    /// <summary>Отображает необязательную ошибку маршрута без отмены или повтора исходного Save.</summary>
    public DocumentSaveIssue SaveIssue => State switch
    {
        ElectronicFormRouteState.EditorOpened or ElectronicFormRouteState.SelectedPersisted or ElectronicFormRouteState.ChoiceRequired => DocumentSaveIssue.None,
        ElectronicFormRouteState.Denied => DocumentSaveIssue.Denied,
        ElectronicFormRouteState.Conflict => DocumentSaveIssue.Conflict,
        ElectronicFormRouteState.Cancelled => DocumentSaveIssue.Cancelled,
        ElectronicFormRouteState.TimedOut => DocumentSaveIssue.TimedOut,
        ElectronicFormRouteState.Unavailable => DocumentSaveIssue.CapabilityUnavailable,
        _ => DocumentSaveIssue.DependencyFailed
    };
}

/// <summary>Зафиксированные сведения продолжения разделяют регистрацию окна, инициализацию, маршрут и серверное сохранение.</summary>
public sealed record CommittedSaveFormResult(CommittedSaveFormHandoff Capture, bool OwnershipRegistered, ElectronicFormRouteResult Route);
