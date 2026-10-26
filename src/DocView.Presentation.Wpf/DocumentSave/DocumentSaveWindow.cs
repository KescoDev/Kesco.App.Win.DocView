using System.Collections.Immutable;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Source-shaped two-step AddDBDoc new-document review over portable save state and explicit directory choices.</summary>
/// <remarks>Composition supplies borrowed current services and bounded stand choices, never a native fallback.
/// This window owns its ViewModel/initialization/actual Closed observation. UI events replace detached input
/// or invoke commands; no SQL, filesystem or encoding logic belongs here. Unknown outcomes expose recovery
/// only. Cancellation drains commands/prompts before closure and preserves coordinator-owned durable evidence.</remarks>
internal sealed partial class DocumentSaveWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentSaveViewModel model;
    private readonly ILogger logger;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ComboBox type;
    private readonly TextBox name = new(), number = new(), description = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
    private readonly DatePicker date = new();
    private readonly CheckBox customName = DialogCaptions.Static(new CheckBox(){ Content = "Документ имеет название, отличное от типа" }, ContentControl.ContentProperty);
    private readonly CheckBox noNumber = DialogCaptions.Static(new CheckBox(){ Content = "у документа нет номера" }, ContentControl.ContentProperty);
    private readonly ListBox people;
    private readonly StackPanel right = new(), options = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap }, received = new();
    private readonly Button accept = DialogCaptions.Static(new Button(){ Content = "OK", MinWidth = 80 }, ContentControl.ContentProperty), back = DialogCaptions.Static(new Button(){ Content = "Изменить" }, ContentControl.ContentProperty);
    private readonly Button recovery = DialogCaptions.Static(new Button(){ Content = "Проверить результат" }, ContentControl.ContentProperty), pick = DialogCaptions.Static(new Button(){ Content = "Выбрать файл…" }, ContentControl.ContentProperty);
    private bool changing, closing, allowClose;
    private Task initialization = Task.CompletedTask;
    private Task? shutdown;
    private readonly Grid body;
    private readonly DockPanel root;
    private readonly DockPanel footer;
    private readonly PagedSaveDirectoryViewModel? directories;
    private readonly OwnedSaveDirectoryPicker? directoryPicker;
    private readonly CancellationTokenSource directoryLifetime = new();
    private readonly Button chooseType = DialogCaptions.Static(new Button() { Content = "Выбрать", MinWidth = 66, MinHeight = 22 }, ContentControl.ContentProperty), choosePersons = DialogCaptions.Static(new Button(){ Content = "Выбрать…" }, ContentControl.ContentProperty), chooseStorage = new() { Content = "…", MinWidth = 24 };

    /// <summary>Constructs visual sections only; directory display does not authorize writes or open selected files.</summary>
    internal DocumentSaveWindow(DocumentSaveViewModel model, ILoggerFactory logging,
        IReadOnlyList<LookupEntry> types, IReadOnlyList<LookupEntry> persons, IReadOnlyList<LookupEntry> storages, bool nativeDirectories = false,
        PagedSaveDirectoryViewModel? directories = null)
    {
        this.model = model ?? throw new ArgumentNullException(nameof(model));
        logger = logging.CreateLogger<DocumentSaveWindow>(); ValidateChoices(types); ValidateChoices(persons); ValidateChoices(storages, allowZero: true);
        if (directories is not null && !nativeDirectories) throw new ArgumentException("Native picker requires native directories.");
        this.directories = directories; directoryPicker = directories is null ? null : new(this, directories, logger);
        if (model.IsSimulator == nativeDirectories) throw new ArgumentException("Directory provenance differs from save backend.", nameof(model));
        Title = "Сохранение документа в архив";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; SizeToContent = SizeToContent.WidthAndHeight;
        LegacyParityVisuals.Dialog(this); AutomationProperties.SetAutomationId(this, "Save.New.Window");
        root = new DockPanel(); Content = root;
        footer = new DockPanel { Margin = new Thickness(4, 20, 10, 11) }; DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        DockPanel.SetDock(actions, Dock.Right); footer.Children.Add(actions);
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", MinWidth = 79 }, ContentControl.ContentProperty); cancel.Click += (_, _) => Close();
        foreach (var button in new[] { recovery, accept, cancel })
        {
            // Runtime footer classes differ from compact directory buttons and source Designer scaling.
            button.MinHeight = 25; button.Padding = new Thickness(8, 3, 8, 3);
            button.HorizontalContentAlignment = HorizontalAlignment.Center; button.VerticalContentAlignment = VerticalAlignment.Center;
            button.Margin = new Thickness(button == accept ? 0 : 9, 0, 0, 0); actions.Children.Add(button);
        }
        accept.Click += async (_, _) =>
        {
            if (model.State is DocumentSaveDialogState.Completed or DocumentSaveDialogState.Captured) { Close(); return; }
            if (model.RequisitesAccepted) await model.SaveCommand.ExecuteAsync(); else await model.ReviewRequisitesCommand.ExecuteAsync();
            if (model.State == DocumentSaveDialogState.Captured) Close();
        };
        recovery.Command = model.RecoverCommand; footer.Children.Add(status);
        Id(accept, "Accept"); Id(cancel, "Cancel"); Id(recovery, "Recover"); Id(status, "Status");
        body = new Grid { Margin = new Thickness(4, 0, 18, 0) }; body.ColumnDefinitions.Add(new() { Width = new GridLength(297) }); body.ColumnDefinitions.Add(new() { Width = new GridLength(0) }); root.Children.Add(body);
        var left = new StackPanel(); body.Children.Add(left);
        type = Choices(types); people = new ListBox { ItemsSource = persons, DisplayMemberPath = nameof(LookupEntry.Caption), SelectionMode = SelectionMode.Multiple, MinHeight = 84, MaxHeight = 84 };
        Virtualize(people); Id(people, "Persons");
        var personStyle = new Style(typeof(ListBoxItem));
        personStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, new System.Windows.Data.Binding(nameof(LookupEntry.Caption))));
        people.ItemContainerStyle = personStyle;
        BuildRequisites(left); BuildArchiveOptions(left, right, storages);
        Grid.SetColumn(right, 1); right.Margin = new Thickness(6, 0, 0, 0); body.Children.Add(right);
        WireInput(); model.PropertyChanged += ModelChanged;
        WireDirectories();
        date.Loaded += (_, _) => PresentBlankDateInput();
        Closed += (_, _) => closed.TrySetResult();
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; if (!DialogEscape.ClosePopup(this)) Close(); } };
        Render();
    }

    /// <summary>Shows and owns initialization until actual close; callers observe cancellation through OwnedWindowRequest.</summary>
    internal async Task ShowAsync()
    {
        Show(); initialization = InitializeAsync(); await initialization; await closed.Task;
    }

    /// <summary>Rejects malformed/unbounded fixture lists without assuming native directory authority.</summary>
    private static void ValidateChoices(IReadOnlyList<LookupEntry> values, bool allowZero = false)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Any(x => x is null || x.Id < 0 || !allowZero && x.Id == 0 || string.IsNullOrWhiteSpace(x.Caption)) || values.Select(x => x.Id).Distinct().Count() != values.Count)
            throw new ArgumentException("Invalid directory choices.");
    }

    private static void Id(DependencyObject value, string id)
    {
        AutomationProperties.SetAutomationId(value, "Save.New." + id);
        string? caption = id switch
        { "Type" => "Тип документа", "Name" => "Название документа", "Number" => "Номер документа", "Date" => "Дата", "Description" => "Описание",
            "OriginalStorage" => "Хранилище оригинала", "ChooseType" => "Выбрать тип документа", "ChooseStorage" => "Выбор хранилища", "Persons" => "Выбор лиц", _ => null };
        if (caption is not null && value is UIElement input) DialogCaptions.Name(input, caption);
    }
    /// <summary>Uses recycled item containers; supplying display choices performs no rendering/file or current permission read.</summary>
    private static void Virtualize(ItemsControl items)
    {
        VirtualizingPanel.SetIsVirtualizing(items, true); VirtualizingPanel.SetVirtualizationMode(items, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(items, true);
        items.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
    }
    private static ComboBox Choices(IReadOnlyList<LookupEntry> values)
    {
        var combo = new ComboBox { ItemsSource = values, DisplayMemberPath = nameof(LookupEntry.Caption), SelectedValuePath = nameof(LookupEntry.Id), MinWidth = 150 };
        Virtualize(combo); return combo;
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs args) => Render();

    /// <summary>Copies raw UI input to a detached draft; selected persons keep existing order before newly added choices.</summary>
    private void WireInput()
    {
        void InputChanged()
        {
            if (changing || !model.CanEditRequisites) return;
            var selected = people.SelectedItems.Cast<LookupEntry>().Select(x => x.Id).ToArray();
            var ordered = model.Input.EditablePersonIds.Where(selected.Contains).Concat(selected.Where(x => !model.Input.EditablePersonIds.Contains(x))).ToImmutableArray();
            model.UpdateInput(model.Input with
            {
                Values = model.Input.Values with
                {
                    TypeId = type.SelectedValue is int id ? id : 0,
                    Name = name.Text,
                    Number = number.Text,
                    Date = date.SelectedDate is { } value ? DateOnly.FromDateTime(value) : null
                },
                UseCustomName = customName.IsChecked == true,
                NoNumber = noNumber.IsChecked == true,
                EditablePersonIds = ordered
            });
        }
        type.SelectionChanged += async (_, _) => { if (changing) return; InputChanged(); await model.RefreshTypeCommand.ExecuteAsync(); };
        people.SelectionChanged += (_, _) => InputChanged(); name.TextChanged += (_, _) => InputChanged(); number.TextChanged += (_, _) => InputChanged();
        date.SelectedDateChanged += (_, _) => InputChanged();
        customName.Checked += (_, _) => InputChanged(); customName.Unchecked += (_, _) => InputChanged();
        noNumber.Checked += (_, _) => InputChanged(); noNumber.Unchecked += (_, _) => InputChanged();
        description.TextChanged += (_, _) => { if (!changing) model.UpdateDescription(description.Text); };
    }
}
