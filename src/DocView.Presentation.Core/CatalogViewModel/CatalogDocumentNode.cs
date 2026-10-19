using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Закреплённый корень DocumentNode прежнего приложения или непосредственная группа оснований и результатов; граф документов рекурсивно не раскрывается.</summary>
/// <remarks>Roots retain stable document identity. Expansion loads at most two groups; their DocGrid pages are
/// independently lazy. Cyclic links therefore cannot create unbounded recursive tree nodes.</remarks>
public sealed class CatalogDocumentNode(int documentId,string caption,CatalogLinkDirection direction=CatalogLinkDirection.Both,bool root=true,bool placeholder=false) : INotifyPropertyChanged
{
    private bool expanded,selected;
    /// <summary>Разрешённый сохранённый идентификатор документа, независимый от исполняющего оператора и архивного лица.</summary>
    public int DocumentId {get;}=documentId;
    /// <summary>Одно направление прямых связей либо объединение корня.</summary>
    public CatalogLinkDirection Direction {get;}=direction;
    /// <summary>Только корни могут раскрываться и удаляться из настройки закрепления.</summary>
    public bool IsRoot {get;}=root;
    /// <summary>Подсказка раскрытия, не документ или контекст полномочий.</summary>
    public bool IsPlaceholder {get;}=placeholder;
    /// <summary>Исходное отображаемое название или подпись группы.</summary>
    public string Caption {get;}=caption;
    /// <summary>Заголовки DocumentNode не являются счётчиками непрочитанного рабочих папок.</summary>
    public bool HasUnread=>false;
    /// <summary>Селектор общего дерева в области корня или группы, а не произвольного рабочего идентификатора.</summary>
    public string AutomationId=>IsPlaceholder?"Pinned.Placeholder":$"Pinned.{DocumentId}.{Direction}";
    /// <summary>Не более двух групп прямых связей; заполнители не вызывают предварительных чтений графа.</summary>
    public ObservableCollection<CatalogDocumentNode> Children {get;}=root&&!placeholder?[new(documentId,"Раскрыть связи…",root:false,placeholder:true)]:[];
    /// <summary>Наличие групп корня загружено.</summary>
    public bool Loaded {get;private set;}
    /// <summary>Независимое состояние раскрытия.</summary>
    public bool IsExpanded {get=>expanded;set{if(expanded==value)return;expanded=value;PropertyChanged?.Invoke(this,new(nameof(IsExpanded)));}}
    /// <summary>Восстановленное выделение модели.</summary>
    public bool IsSelected {get=>selected;internal set{if(selected==value)return;selected=value;PropertyChanged?.Invoke(this,new(nameof(IsSelected)));}}
    /// <summary>Публикует только существующие разрешённые прямые группы; их раскрытие намеренно отключено.</summary>
    internal void Apply(bool bases,bool results)
    {Children.Clear();if(bases)Children.Add(new(DocumentId,"Основания",CatalogLinkDirection.Bases,false));if(results)Children.Add(new(DocumentId,"Вытекающие",CatalogLinkDirection.Results,false));Loaded=true;PropertyChanged?.Invoke(this,new(null));}
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}
