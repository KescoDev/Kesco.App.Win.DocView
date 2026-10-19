using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственная локальная карточка аудита только для чтения из модели свойств; внешние профили сотрудников остаются недоступны.</summary>
/// <remarks>Uses only detached already-loaded facts. No browser, database, background task or owned native image exists.
/// The completion signal follows actual Closed; owner cancellation uses OwnedWindowRequest to close this window.</remarks>
internal sealed class DocumentPropertyAuditWindow : Window
{
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Создаёт ограниченные локальные поля без получения и выдумывания контактов и профиля сотрудника.</summary>
    internal DocumentPropertyAuditWindow(DocumentPropertyAuditCard card)
    {
        LegacyParityVisuals.Dialog(this);
        Title = card.RoleCaption; Width = 420; Height = 240; MinWidth = 320; MinHeight = 220;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetAutomationId(this, "Properties.Audit.Window");
        var layout = new DockPanel { Margin = new Thickness(12) }; Content = layout;
        var close = DialogCaptions.Static(new Button { Content = "Закрыть", Width = 85, Height = 26, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(close, "Properties.Audit.Close"); close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Bottom); layout.Children.Add(close);
        var fields = new StackPanel(); layout.Children.Add(new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        void Field(string value, string id)
        {
            var text = new TextBox
            {
                Text = value,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = InterfaceBrushes.Window,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            };
            AutomationProperties.SetAutomationId(text, id); fields.Children.Add(text);
            AutomationProperties.SetName(text, id switch
            {
                "Properties.Audit.Employee" => "Сотрудник",
                "Properties.Audit.Identity" => "Идентификаторы сотрудника и документа",
                "Properties.Audit.Timestamp" => "Дата изменения",
                _ => "Доступность профиля и контактов"
            });
        }
        Field(card.EmployeeCaption, "Properties.Audit.Employee");
        Field($"Сотрудник: #{card.EmployeeId}; документ: #{card.DocumentId}", "Properties.Audit.Identity");
        Field(DocumentPropertyAuditDisplay.Format(card.TimestampUtc), "Properties.Audit.Timestamp");
        Field("Профиль и контакты недоступны. Показаны сведения из реквизитов документа.", "Properties.Audit.Unavailable");
        Closed += (_, _) => completion.TrySetResult();
    }

    /// <summary>Показывает немодально под владельцем свойств и завершается только после фактического закрытия.</summary>
    internal Task ShowOwnedAsync() { Show(); return completion.Task; }
}
