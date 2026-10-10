using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Source all/own/checked/hidden note visibility dialog with a virtualized metadata-only label list.</summary>
/// <remarks>Owns its detached model and joins the author read before actual closure. The parent surface
/// owns the finite request and applies the returned filter after closure; this window never changes
/// image history/output. Group metadata for the full retained document loads without decoding offscreen pixels.</remarks>
internal sealed class EditorAnnotationGroupsWindow : Window, IOwnedLookupWindow
{
    private readonly EditorAnnotationGroupsViewModel model;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool closing, allowClose;
    internal EditorAnnotationViewIntent? Result { get; private set; }
    internal EditorAnnotationGroupsWindow(EditorAnnotationGroupsViewModel model)
    {
        LegacyParityVisuals.Dialog(this);
        this.model = model; DataContext = model; Title = "Отображение заметок"; Width = 420; Height = 470; MinWidth = 320; MinHeight = 330;
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; AutomationProperties.SetAutomationId(this, "Editor.Groups.Window");
        var root = new DockPanel { Margin = new Thickness(12) }; Content = root;
        var mode = new ComboBox
        {
            DisplayMemberPath = "Content",
            SelectedValuePath = "Tag",
            Margin = new Thickness(0, 0, 0, 8)
        };
        foreach (var pair in new Dictionary<EditingAnnotationViewMode, string>
            { [EditingAnnotationViewMode.All] = "Все заметки", [EditingAnnotationViewMode.CurrentGroup] = "Заметки текущего автора", [EditingAnnotationViewMode.SelectedGroups] = "Выбранные группы", [EditingAnnotationViewMode.Hidden] = "Скрыть заметки" })
        { var item = new ComboBoxItem { Tag = pair.Key, Content = pair.Value }; DesktopLanguagePresentation.Mark(item, ContentControl.ContentProperty); mode.Items.Add(item); }
        mode.SetBinding(ComboBox.SelectedValueProperty, new Binding(nameof(model.Mode)) { Mode = BindingMode.TwoWay });
        AutomationProperties.SetAutomationId(mode, "Editor.Groups.Mode"); DialogCaptions.Name(mode, "Отображение заметок"); DockPanel.SetDock(mode, Dock.Top); root.Children.Add(mode);
        var hint = DialogCaptions.Static(new TextBlock { Text = "Группы заметок всего документа", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) }, TextBlock.TextProperty);
        DesktopLanguagePresentation.Mark(hint, TextBlock.TextProperty);
        DockPanel.SetDock(hint, Dock.Top); root.Children.Add(hint);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); footer.Children.Add(status);
        var retry = LegacyParityVisuals.ActionButton(new Button { Content = "Повторить чтение групп", Command = model.LoadCommand, Margin = new Thickness(3), Padding = new Thickness(5) });
        AutomationProperties.SetAutomationId(retry, "Editor.Groups.Retry"); footer.Children.Add(retry);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; footer.Children.Add(buttons);
        var ok = LegacyParityVisuals.ActionButton(new Button { Content = "OK", IsDefault = true, MinWidth = 80, Margin = new Thickness(3), Padding = new Thickness(5) });
        ok.SetBinding(IsEnabledProperty, new Binding(nameof(model.CanConfirm))); AutomationProperties.SetAutomationId(ok, "Editor.Groups.OK");
        ok.Click += (_, _) => { if (model.TryAccept(out var result)) { Result = result; Close(); } }; buttons.Children.Add(ok);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", MinWidth = 80, Margin = new Thickness(3), Padding = new Thickness(5) });
        AutomationProperties.SetAutomationId(cancel, "Editor.Groups.Cancel"); cancel.Click += (_, _) => Close(); buttons.Children.Add(cancel);
        var groups = new ListBox { BorderThickness = new Thickness(1), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        groups.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Groups))); AutomationProperties.SetAutomationId(groups, "Editor.Groups.List");
        DialogCaptions.Associate(groups, hint, "Группы заметок всего документа");
        VirtualizingPanel.SetIsVirtualizing(groups, true); VirtualizingPanel.SetVirtualizationMode(groups, VirtualizationMode.Recycling); VirtualizingPanel.SetCacheLength(groups, new VirtualizationCacheLength(0));
        var checkbox = new FrameworkElementFactory(typeof(CheckBox)); checkbox.SetBinding(ContentControl.ContentProperty, new Binding(nameof(EditorAnnotationGroupChoice.Group)));
        checkbox.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(EditorAnnotationGroupChoice.Selected)) { Mode = BindingMode.TwoWay });
        groups.ItemTemplate = new DataTemplate { VisualTree = checkbox }; root.Children.Add(groups);
        Loaded += async (_, _) => { if (!closing) await model.LoadCommand.ExecuteAsync(); };
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; if (!DialogEscape.ClosePopup(this)) Close(); } };
        Closed += (_, _) => completion.TrySetResult();
    }
    internal Task PickAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        try { await model.DisposeAsync(); }
        finally
        {
            // An already completed load may dispose synchronously. WPF forbids Close inside the original OnClosing stack.
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
    }
}
