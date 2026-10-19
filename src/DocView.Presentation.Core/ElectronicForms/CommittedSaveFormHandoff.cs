using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Зафиксированное продолжение формы уже записанного документа собственного механизма; не содержит текущего выбора или ввода сохранения.</summary>
/// <remarks>The native optional-action owner validates its completion receipt and actor before constructing this
/// handoff. The existing form services independently recheck current document/type/contract authority. Ownership
/// transfer and browser navigation are not evidence that the server persisted electronic data.</remarks>
public sealed record CommittedSaveFormHandoff
{
    /// <summary>Точный записанный документ, независимый от последующей навигации рабочей области.</summary>
    public DocumentLinkScope Scope { get; }
    /// <summary>Запрашивает существующий процесс дочернего договора вместо редактора формы документа.</summary>
    public bool IsChild { get; }

    /// <summary>Принимает фактические проверенные идентификаторы собственного механизма; не предоставляет порт сохранения, замены или повтора артефакта.</summary>
    public CommittedSaveFormHandoff(DocumentSaveIdentities identities, bool isChild)
    {
        ArgumentNullException.ThrowIfNull(identities); identities.Validate();
        Scope = new(new DocumentNodeContext(identities.DocumentId), identities.DocumentId);
        IsChild = isChild;
    }
}
