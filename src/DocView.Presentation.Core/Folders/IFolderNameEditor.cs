using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Контракт представления, общий для немодального окна ввода имени при создании и переименовании; без типов WPF и поставщика.</summary>
/// <remarks>The owning window calls on its UI context, awaits saves and disposes the editor on close.</remarks>
public interface IFolderNameEditor : IFolderOperation
{
    /// <summary>Начальный текст для пользователя; никогда не обновляется навигацией окна владельца.</summary>
    string InitialName { get; }
    /// <summary>Подтверждённый результат создания или переименования; null до успешной фиксации.</summary>
    WorkFolder? SavedFolder { get; }
    /// <summary>Владеет одним сохранением; закрытие отменяет и наблюдает его до освобождения ресурсов.</summary>
    Task SaveAsync(string input);
}
