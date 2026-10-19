using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Независимые параметры загрузки и компоновки источника; отмена и значения по умолчанию не меняют заимствованную рабочую область.</summary>
public sealed class DocumentLoadSettingsDraft(WorkspaceLayoutPreference original)
{
    /// <summary>Размещение основного источника: между, слева, снизу.</summary>
    public int MainPlacement { get; set; } = original.MessagePlacement;
    /// <summary>Значение по умолчанию только для новых независимых дочерних окон.</summary>
    public int ChildPlacement { get; set; } = original.SubWindowMessagePlacement;
    /// <summary>Пассивное чтение сообщения перед загрузкой изображения.</summary>
    public bool MessagesFirst { get; set; } = original.LoadMessagesFirst;
    /// <summary>Предпочитаемый вариант следующего документа, независимый от текущего выбора.</summary>
    public bool Web { get; set; } = original.ShowWebPanel;
    /// <summary>Панель команд TIFF по умолчанию; не скрывает аннотации.</summary>
    public bool Notes { get; set; } = original.ShowNoteBar;
    /// <summary>Значение по умолчанию личного сообщения по одному документу, фиксируемое при открытии нового редактора сообщения.</summary>
    public bool PersonMessage { get; set; } = original.PersonMessage;
    /// <summary>Явное включение ввода штрихкода собственного главного окна; не включает сканер и глобальный перехват.</summary>
    public bool CatchBarcode { get; set; } = original.CatchBarcode;
    /// <summary>Исходные значения по умолчанию влияют только на этот черновик.</summary>
    public void Defaults() { MainPlacement = ChildPlacement = 0; MessagesFirst = Web = Notes = CatchBarcode = false; PersonMessage = true; }
    /// <summary>Объединяет с последним снимком, сохраняя параллельные изменения разделителя и миниатюр.</summary>
    public WorkspaceLayoutPreference Build(WorkspaceLayoutPreference latest)
    {
        if (MainPlacement is < 0 or > 2 || ChildPlacement is < 0 or > 2) throw new InvalidDataException("Invalid message placement.");
        return latest with { MessagePlacement = MainPlacement, SubWindowMessagePlacement = ChildPlacement,
            LoadMessagesFirst = MessagesFirst, ShowWebPanel = Web, ShowNoteBar = Notes, PersonMessage = PersonMessage, CatchBarcode = CatchBarcode };
    }
}
