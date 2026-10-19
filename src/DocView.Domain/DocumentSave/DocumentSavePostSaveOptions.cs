namespace DocView.Domain;

/// <summary>Неизменные исходные варианты продолжения диалога сохранения, отдельные от обязательного завершения файла и метаданных.</summary>
/// <remarks>Captured once by B13 Presentation. ReturnToSource preserves the source Yes-handler contract; normal
/// active AddDBDoc uses OK. Remember=false clears the session template after a verified native completion.
/// These flags grant no rights to Work, messages or form persistence; owning ports recheck current authority.</remarks>
public sealed record DocumentSavePostSaveOptions(DocumentSaveOptionChoices Choices, bool RememberTemplate,
    bool OpenInNewWindow, bool CreateElectronicForm, bool CreateSlaveElectronicForm, bool ReturnToSource = false)
{
    /// <summary>Признак выполнения продолжением исходных действий Work, сообщения, нового окна и обычной формы.</summary>
    public bool ContinueOnDesktop => !ReturnToSource;
    /// <summary>Исходное подавление сообщения для подчинённой формы; получатель и разрешение отправки не предполагаются.</summary>
    public bool OfferMessage => ContinueOnDesktop && Choices.SendMessage && !CreateSlaveElectronicForm;
    /// <summary>Исходное правило обязательного диалога: отсутствие AddToWork независимо от доступности флажка.</summary>
    public bool ForceMessage => !Choices.AddToWork;
    /// <summary>Отклоняет неверную зафиксированную зависимость флажков без ввода-вывода и изменения выбора.</summary>
    public void Validate()
    { ArgumentNullException.ThrowIfNull(Choices); Choices.Validate(); }
}
