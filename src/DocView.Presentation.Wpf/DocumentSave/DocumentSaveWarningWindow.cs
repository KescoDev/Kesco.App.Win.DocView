using System.Collections.Immutable;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Explicit approval of captured creation warnings; no document data, mutation or provider errors are displayed.</summary>
/// <remarks>Owned by DocumentSaveInteraction until actual Closed. Every dismissal except the affirmative
/// button means rejection. The interaction supplies cancellation/deadline and observes prompt teardown.</remarks>
internal sealed class DocumentSaveWarningWindow : Window
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Accepted { get; private set; }

    internal DocumentSaveWarningWindow(ImmutableArray<DocumentPropertyIssue> warnings)
    {
        if (warnings.IsDefaultOrEmpty || warnings.Distinct().Count() != warnings.Length)
            throw new ArgumentException("Invalid save warnings.");
        var labels = warnings.Select(Label).ToArray();
        LegacyParityVisuals.Dialog(this);
        Title = "Сохранение документа";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 440; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Save.Warnings.Window");
        var root = new StackPanel { Margin = new Thickness(14) }; Content = root;
        foreach (var label in labels) root.Children.Add(DialogCaptions.Static(new TextBlock
        { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }, TextBlock.TextProperty));
        root.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Продолжить сохранение?", Margin = new Thickness(0, 4, 0, 12) }, TextBlock.TextProperty));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        root.Children.Add(actions);
        var yes = LegacyParityVisuals.ActionButton(new Button { Content = "Продолжить", MinWidth = 95, Padding = new Thickness(7, 4, 7, 4) });
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", MinWidth = 95, Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(6, 0, 0, 0), IsDefault = true });
        AutomationProperties.SetAutomationId(yes, "Save.Warnings.Accept");
        AutomationProperties.SetAutomationId(cancel, "Save.Warnings.Cancel");
        actions.Children.Add(yes); actions.Children.Add(cancel);
        yes.Click += (_, _) => { Accepted = true; Close(); };
        cancel.Click += (_, _) => Close();
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => closed.TrySetResult();
    }

    /// <summary>Shows modeless interaction and returns only after the owned HWND actually closes.</summary>
    internal Task ReviewAsync() { Show(); return closed.Task; }

    /// <summary>Maps only explicit confirmable issues; blocking/unknown issues must never become an approval prompt.</summary>
    private static string Label(DocumentPropertyIssue value) => value switch
    {
        DocumentPropertyIssue.MissingCustomName => "Название документа не указано.",
        DocumentPropertyIssue.FutureDate => "Дата документа находится в будущем.",
        DocumentPropertyIssue.NumberWithoutDigits => "Номер документа не содержит цифр.",
        DocumentPropertyIssue.SinglePerson => "Выбрано только одно лицо.",
        DocumentPropertyIssue.CountryMismatch => "Страна выбранных лиц не соответствует типу документа.",
        DocumentPropertyIssue.MissingDate => "Дата документа не указана.",
        _ => throw new ArgumentException("Issue requires editing rather than warning approval.")
    };
}
