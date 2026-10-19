using System.Windows;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Собственная маршрутизация окон свойств; переносимое состояние оболочки и редактора владеет возможностями, проверкой и историей.</summary>
internal sealed partial class MainWindow
{
    private readonly Func<DocumentReadContext, int, Window, DocumentPropertiesWindow>? propertiesWindowFactory;
    /// <summary>Фиксирует единственную карточку точного источника, ожидает закрытие редактора, затем обновляет результаты предпринятой записи.</summary>
    private async Task OpenPropertiesAsync()
    {
        if (closing || !shell.CanOpenDocumentProperties || propertiesWindowFactory is null ||
            workspace.Details is not { } details || workspace.ReadContext is not { } context) return;
        var window = propertiesWindowFactory(context, details.DocumentId, this); workWindow = window; UpdateState();
        try
        {
            var result = await window.ShowOwnedAsync();
            if (closing) return;
            // Обновление выполняется только после освобождения состояния собственного окна через обычную очередь рабочего пространства.
            workWindow = null; UpdateState();
            if (result.NeedsRefresh) await workspace.RefreshAsync();
            if (result.Merge is not null && activeStatus is { } status) status.Text = "Объединение пока недоступно. Реквизиты не сохранены.";
        }
        finally { await window.CloseOwnedAsync(); if (ReferenceEquals(workWindow, window)) workWindow = null; if (!closing) UpdateState(); }
    }
}
