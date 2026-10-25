using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>Explicit selection of a server-discovered archive; display never grants filesystem or save authority.</summary>
internal sealed class NativeSaveArchiveWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ComboBox archives;
    internal NativeDocumentSaveArchive? Selected { get; private set; }

    internal NativeSaveArchiveWindow(IReadOnlyList<NativeDocumentSaveArchive> choices)
    {
        if (choices.Count is < 1 or > 32 || choices.Select(x => x.ArchiveId).Distinct().Count() != choices.Count)
            throw new ArgumentException("Invalid archive choices.");
        LegacyParityVisuals.Dialog(this);
        Title = "Выберите архив сохранения";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 380; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize;
        AutomationProperties.SetAutomationId(this, "Save.Native.Archive.Window");
        var body = new StackPanel { Margin = new Thickness(12) }; Content = body;
        archives = new ComboBox
        {
            ItemsSource = choices.Select(x => new Choice(x, $"Архив № {x.ArchiveId} ({x.Server})")).ToArray(),
            DisplayMemberPath = nameof(Choice.Caption),
            SelectedIndex = 0,
            Margin = new Thickness(0, 0, 0, 12)
        };
        AutomationProperties.SetAutomationId(archives, "Save.Native.Archive.Selection"); DialogCaptions.Name(archives, "Выберите архив сохранения"); body.Children.Add(archives);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; body.Children.Add(buttons);
        var accept = LegacyParityVisuals.ActionButton(new Button { Content = "ОК", MinWidth = 85, IsDefault = true });
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", MinWidth = 85, IsCancel = true, Margin = new Thickness(8, 0, 0, 0) });
        AutomationProperties.SetAutomationId(accept, "Save.Native.Archive.Accept");
        AutomationProperties.SetAutomationId(cancel, "Save.Native.Archive.Cancel");
        accept.Click += (_, _) => { Selected = (archives.SelectedItem as Choice)?.Archive; Close(); };
        cancel.Click += (_, _) => Close(); buttons.Children.Add(accept); buttons.Children.Add(cancel);
        Closed += (_, _) => closed.TrySetResult();
    }

    internal Task ShowAsync() { Show(); return closed.Task; }
    public Task CloseOwnedAsync() { if (!closed.Task.IsCompleted) Close(); return closed.Task; }
    private sealed record Choice(NativeDocumentSaveArchive Archive, string Caption)
    {
        public override string ToString() => nameof(Choice);
    }
}
