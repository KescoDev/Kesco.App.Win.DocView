using DocView.Application;
using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Элемент общего дерева для независимого внешнего источника; не даёт полномочий архива или работы.</summary>
public sealed record ExternalNavigationNode(LegacyWorkspaceContext Kind, string Caption, string AutomationId) : INotifyPropertyChanged
{
    public string Caption { get; private set; } = Caption;
    public void Rename(string caption)
    {
        if (Caption == caption) return;
        Caption = caption;
        PropertyChanged?.Invoke(this, new(nameof(Caption)));
    }
    /// <summary>Метаданные, обнаруженные явным чтением источника; раскрытие не выполняет ввод-вывод.</summary>
    public IEnumerable<LocalFileNavigationNode> Children => DirectoryNode is { } node ? node.Children : [];
    public LocalFileNavigationNode? DirectoryNode { get; private set; }
    public string? ScannerPath { get; init; }
    public bool Complete { get; private set; }
    public void MarkIncomplete() { Complete = false; PropertyChanged?.Invoke(this,new(nameof(Complete))); }
    public void InstallDirectory(LocalFileNavigationNode directory, bool complete)
    {
        if (DirectoryNode is not null) DirectoryNode.PropertyChanged -= DirectoryChanged;
        DirectoryNode = directory; Complete = complete; directory.PropertyChanged += DirectoryChanged;
        PropertyChanged?.Invoke(this, new(null));
    }
    private void DirectoryChanged(object? sender, PropertyChangedEventArgs args) => PropertyChanged?.Invoke(this, new(nameof(IsSelected)));
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>У внешних источников нет вымышленного состояния непрочитанных рабочих сообщений.</summary>
    public bool HasUnread => false;
    /// <summary>Без предварительного раскрытия удалённых папок.</summary>
    public bool IsExpanded { get; set; }
    /// <summary>Главное окно сохраняет фактический архивный выбор, пока активно независимое внешнее представление.</summary>
    public bool IsSelected => DirectoryNode?.IsSelected == true;
}
