namespace DocView.Domain;

/// <summary>Идентичность дочернего элемента прежнего списка связей: поле документа, тип документа или точная связь.</summary>
public enum DocumentLinkNodeKind
{
    /// <summary>Именованное поле документа; связанные документы загружаются только при раскрытии.</summary>
    Field,
    /// <summary>Группировка связей без поля по типам при достижении настроенного порога.</summary>
    Type,
    /// <summary>Одна точная прямая связь, а не рекурсивно раскрываемый граф документов.</summary>
    Document
}
/// <summary>Независимый от поставщика постоянный идентификатор внутри зафиксированных корня и направления; узлы документов используют идентификаторы связей.</summary>
public sealed record DocumentLinkNodeKey(DocumentLinkNodeKind Kind,int Id);
/// <summary>Один разрешённый элемент всплывающего списка; только узлы Document содержат идентификатор целевого документа.</summary>
public sealed record DocumentLinkTreeItem(DocumentLinkNodeKey Key,string Caption,int? DocumentId,bool HasChildren)
{
    /// <summary>Неформатированные исходные метаданные листа; локализованное форматирование названия выполняет представление.</summary>
    public DocumentCaptionData? Document {get;init;}
}
/// <summary>Отделённые поля названия документа для дерева и всплывающих списков; без байтов изображения и владения действующими зависимостями.</summary>
public sealed record DocumentCaptionData(int DocumentId,string Title,string TypeName,string Number,DateTime? DocumentDate,string Description);
/// <summary>Ограниченная область непосредственных потомков; HasMore не означает единый снимок между запросами.</summary>
public sealed record DocumentLinkTreePage(IReadOnlyList<DocumentLinkTreeItem> Items,bool HasMore);
/// <summary>Неизменные исходные настройки отображения MenuList, отдельные от прав и фильтров каталога.</summary>
public sealed record DocumentLinkViewPreferences
{
    /// <summary>Число связей без поля, при котором прямые листья заменяются группами типов; исходное значение по умолчанию 15.</summary>
    public int TypeGroupingThreshold {get;}
    /// <summary>Внутри группы типа: 0 — порядок связи, 1 — дата по возрастанию, 2 — дата по убыванию.</summary>
    public int Sort {get;}
    /// <summary>Фиксирует проверенные настройки; переопределения предоставляет владеющая операция настроек представления.</summary>
    public DocumentLinkViewPreferences(int typeGroupingThreshold=15,int sort=2)
    {if(typeGroupingThreshold<0||sort is <0 or >2)throw new ArgumentOutOfRangeException(nameof(typeGroupingThreshold));TypeGroupingThreshold=typeGroupingThreshold;Sort=sort;}
}
