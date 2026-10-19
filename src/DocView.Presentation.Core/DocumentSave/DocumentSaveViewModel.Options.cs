using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Переходы исходных флажков сохранения, отдельные от записи настроек и действий после сохранения.</summary>
public sealed partial class DocumentSaveViewModel
{
    /// <summary>Намерение открытия окна рабочего стола доступно только для обычного редактируемого продолжения, не для возврата только источника.</summary>
    public bool CanChooseOpenInNewWindow => CanEdit && PostSave is { ContinueOnDesktop: true };

    /// <summary>Намерение шаблона сеанса требует существующего редактируемого снимка параметров; этот флаг ничего не сохраняет.</summary>
    public bool CanChooseRememberTemplate => CanEdit && PostSave is not null;

    /// <summary>Фиксирует исходный независимый выбор нового окна; фактические полномочия проверяются повторно после собственного завершения.</summary>
    public void ChooseOpenInNewWindow(bool value)
    {
        if (!CanChooseOpenInNewWindow || PostSave is not { } plan) return;
        UpdatePostSave(plan with { OpenInNewWindow = value });
    }

    /// <summary>Фиксирует намерение запомнить или очистить только в сеансе без сохранения текущих полей и запуска продолжения.</summary>
    public void ChooseRememberTemplate(bool value)
    {
        if (!CanChooseRememberTemplate || PostSave is not { } plan) return;
        UpdatePostSave(plan with { RememberTemplate = value });
    }

    /// <summary>Исходный флажок навигации доступен только для редактируемого сохранения Work.</summary>
    public bool CanChooseOpenSaved => CanEdit && PostSave is { Choices.AddToWork: true };

    /// <summary>Получение документа и выбор Work определяют, может ли пользователь выбирать уведомление.</summary>
    public bool CanChooseSendMessage => CanEdit && PostSave is { Choices.CanChooseMessage: true };

    /// <summary>Применяет исходное событие Work без перезагрузки настроек и восстановления прежних значений флажков.</summary>
    public void ChooseAddToWork(bool value)
    {
        if (!CanEdit || PostSave is not { } plan) return;
        UpdatePostSave(plan with { Choices = plan.Choices.ChangeWork(value, defaults.MessageRequired) });
    }

    /// <summary>Фиксирует разрешённое намерение навигации; недоступный ввод не включает навигацию.</summary>
    public void ChooseOpenSaved(bool value)
    {
        if (!CanChooseOpenSaved || PostSave is not { } plan) return;
        UpdatePostSave(plan with { Choices = plan.Choices.ChangeOpenSaved(value) });
    }

    /// <summary>Фиксирует выбор уведомления, только когда исходные правила получения документа разрешают его правку.</summary>
    public void ChooseSendMessage(bool value)
    {
        if (!CanChooseSendMessage || PostSave is not { } plan) return;
        UpdatePostSave(plan with { Choices = plan.Choices.ChangeSendMessage(value) });
    }
}
