using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Исходный шаблон сохранения внутри процесса: тип, необязательная дата и упорядоченные лица, без содержимого документа.</summary>
/// <remarks>Applied to a detached new-document draft by B13; name/number/description/protection remain its own choices.
/// This is neither persisted SQL template data nor permission to create a document.</remarks>
public sealed record DocumentSaveTemplate(int TypeId, DateOnly? Date, ImmutableArray<int> PersonIds)
{
    /// <summary>Отклоняет неверное состояние сеанса без угадывания существующего типа и лица и загрузки их названий.</summary>
    public void Validate()
    {
        if (TypeId <= 0 || Date is { Year: < 1753 } || PersonIds.IsDefaultOrEmpty || PersonIds.Length > 1024 ||
            PersonIds.Any(value => value <= 0) || PersonIds.Distinct().Count() != PersonIds.Length)
            throw new ArgumentException("Invalid save template.");
    }

    /// <summary>Возвращает новый черновик только с полями шаблона; текущие сведения типа и лиц всё ещё требуют проверки.</summary>
    public DocumentPropertyDraft Apply(DocumentPropertyDraft draft)
    {
        Validate(); ArgumentNullException.ThrowIfNull(draft); ArgumentNullException.ThrowIfNull(draft.Values);
        return draft with { Values = draft.Values with { TypeId = TypeId, Date = Date }, EditablePersonIds = PersonIds };
    }
}

/// <summary>Сохранённые необязательные варианты сохранения, отдельные от принудительного сообщения текущего маршрута получения.</summary>
public sealed record DocumentSavePreferences(bool AddToWork, bool OpenSaved, bool SendMessage)
{
    /// <summary>Сохраняет исходную зависимость OpenSaved и обязательное уведомление при сохранениях с требуемым сообщением без добавления в работу.</summary>
    public DocumentSaveOptionChoices ForDialog(bool messageRequired) => new(AddToWork, AddToWork && OpenSaved,
        messageRequired || !AddToWork || SendMessage, AddToWork && !messageRequired);
}

/// <summary>Зафиксированные видимые параметры сохранения; предпочтение сообщения записывается только при доступности этого выбора.</summary>
/// <remarks>CanChooseMessage describes the original checkbox capability, not whether message dispatch is required.
/// The acquisition route owns messageRequired; options do not authorize sending or choose recipients.</remarks>
public sealed record DocumentSaveOptionChoices(bool AddToWork, bool OpenSaved, bool SendMessage, bool CanChooseMessage)
{
    /// <summary>Применяет исходное событие флажка Work, сохраняя принудительные значения при повторном включении Work.</summary>
    /// <remarks>Used by B13 portable dialog state. Unchecking Work clears navigation and forces notification;
    /// rechecking enables choices without restoring an older preference. No preference or provider write occurs.</remarks>
    public DocumentSaveOptionChoices ChangeWork(bool value, bool messageRequired)
    {
        Validate();
        return new(value, value && OpenSaved, messageRequired || !value || SendMessage, value && !messageRequired);
    }

    /// <summary>Принимает навигацию, только когда выбран Work; отключённые элементы не создают недопустимый выбор.</summary>
    public DocumentSaveOptionChoices ChangeOpenSaved(bool value)
    { Validate(); return this with { OpenSaved = AddToWork && value }; }

    /// <summary>Принимает изменение уведомления, только когда исходный флажок его разрешает.</summary>
    public DocumentSaveOptionChoices ChangeSendMessage(bool value)
    { Validate(); return this with { SendMessage = CanChooseMessage ? value : SendMessage }; }

    /// <summary>Проверяет исходные зависимости до использования снимка настройками и необязательными продолжениями.</summary>
    public void Validate()
    {
        if (OpenSaved && !AddToWork || CanChooseMessage && !AddToWork || !CanChooseMessage && !SendMessage)
            throw new ArgumentException("Invalid save options.");
    }
}
