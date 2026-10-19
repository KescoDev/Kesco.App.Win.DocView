using System.Collections.Immutable;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Фактическое завершение окна свойств: необходимость обновления и явная передача объединения сохранению, а не предполагаемое сохранение.</summary>
internal sealed record DocumentPropertiesWindowResult(bool NeedsRefresh, DocumentPropertyMergeHandoff? Merge);

/// <summary>Программная компоновка PropertiesDBDocDialog: реквизиты слева, описание и лица справа, права, защита и аудит снизу.</summary>
/// <remarks>Owns the portable property editor and its asynchronous lifetime; Views only bind state and translate
/// input/viewport events. Recognizable source groups and command sequence, current approximate visual target.
/// Person names/cards are requested only while visible, with one owned coalescing UI pump plus the Core queue.
/// Cancel/owner close drains commands, choosers and the pump before actual Closed completion. No SQL or business
/// validation in this View; framework date parsing reports validity back to portable command state.</remarks>
internal sealed class DocumentPropertiesWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentPropertiesViewModel viewModel;
    private readonly ILogger logger;
    private readonly TaskCompletionSource<DocumentPropertiesWindowResult> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly DataGrid people;
    private readonly Button peoplePrevious, peopleNext;
    private readonly TextBlock personStatus;
    private Task initial = Task.CompletedTask, personPump = Task.CompletedTask;
    private bool closing, allowClose, personPending, pumping;
    private int personOffset;
    private DocumentPropertySnapshot? requestedOriginal;
    private DateOnly? requestedDate;
    private ImmutableArray<int> requestedPeople;

    internal DocumentPropertiesWindow(DocumentPropertiesViewModel viewModel, ILogger<DocumentPropertiesWindow> logger)
    {
        this.viewModel = viewModel; this.logger = logger; DataContext = viewModel; Title = $"Свойства документа ({viewModel.DocumentId})";
        Width = 650; Height = 490; MinWidth = 620; MinHeight = 470; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Properties.Window");
        var layout = new Grid { Margin = new Thickness(8) }; Content = layout;
        // Реквизиты и лица занимают оставшуюся высоту; аудит, состояние и кнопки сохраняют измеренную высоту.
        foreach (var height in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto })
            layout.RowDefinitions.Add(new() { Height = height });

        // Сохраняется исходная двухколоночная верхняя область; каждый раздел привязан к одному замороженному состоянию редактора.
        var top = new Grid(); top.ColumnDefinitions.Add(new() { Width = new GridLength(266, GridUnitType.Star) }); top.ColumnDefinitions.Add(new() { Width = new GridLength(313, GridUnitType.Star) });
        top.RowDefinitions.Add(new() { Height = new GridLength(70) }); top.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); layout.Children.Add(top);
        // Сохраняем доступность длинного ввода только для чтения, не выталкивая аудит и команды за окно.
        var requisiteScroll = new ScrollViewer { Content = Requisites(), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var requisites = Group("Документ", requisiteScroll, new Thickness(0, 0, 7, 0)); Grid.SetRowSpan(requisites, 2); top.Children.Add(requisites);
        var description = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 500, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        BindInput(description, nameof(viewModel.Description), nameof(viewModel.CanEditDescription), "Properties.Description");
        DialogCaptions.Name(description, "Описание документа");
        var descriptionGroup = Group("Описание", description, new Thickness(0, 0, 0, 5)); Grid.SetColumn(descriptionGroup, 1); top.Children.Add(descriptionGroup);
        var personPanel = new DockPanel();
        var personActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(personActions, Dock.Bottom); personPanel.Children.Add(personActions);
        peoplePrevious = new Button { Content = "←", Width = 28, Height = 23 }; AutomationProperties.SetAutomationId(peoplePrevious, "Properties.Persons.Previous"); personActions.Children.Add(peoplePrevious);
        CommandIcons.Toolbar(peoplePrevious, "Properties.Persons.Previous", "Предыдущая страница лиц");
        peopleNext = new Button { Content = "→", Width = 28, Height = 23, Margin = new Thickness(3, 0, 6, 0) }; AutomationProperties.SetAutomationId(peopleNext, "Properties.Persons.Next"); personActions.Children.Add(peopleNext);
        CommandIcons.Toolbar(peopleNext, "Properties.Persons.Next", "Следующая страница лиц");
        DialogCaptions.Name(peoplePrevious, "Предыдущая страница лиц документа");
        DialogCaptions.Name(peopleNext, "Следующая страница лиц документа");
        personActions.Children.Add(Action("Выбрать…", "Properties.Persons.Choose", nameof(viewModel.ChoosePersonsCommand), 85));
        peoplePrevious.Click += (_, _) => QueuePeople(Math.Max(0, personOffset - 100), true); peopleNext.Click += (_, _) => QueuePeople(checked(personOffset + 100), true);
        personStatus = new TextBlock { TextWrapping = TextWrapping.Wrap }; DockPanel.SetDock(personStatus, Dock.Bottom); personPanel.Children.Add(personStatus);
        people = new DataGrid
        {
            IsReadOnly = true,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            CanUserSortColumns = false,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            Margin = new Thickness(0, 0, 0, 4)
        };
        AutomationProperties.SetAutomationId(people, "Properties.Persons.List"); TypeSelectionWindow.Virtualize(people);
        people.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Лицо", Binding = new Binding(nameof(DocumentPropertyPersonDisplay.Caption)) { TargetNullValue = "Недоступное лицо" }, Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        people.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Роль", Binding = new Binding(nameof(DocumentPropertyPersonDisplay.Position)) { Converter = new PersonRole() }, Width = 62 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        people.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "На дату", Binding = new Binding(nameof(DocumentPropertyPersonDisplay.ValidAtDate)) { Converter = new PersonValidity() }, Width = 76 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        people.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("Persons.Page.Items")); personPanel.Children.Add(people);
        var personGroup = Group("Лица", personPanel, new Thickness(0)); Grid.SetColumn(personGroup, 1); Grid.SetRow(personGroup, 1); top.Children.Add(personGroup);

        var rights = new DockPanel(); var rightsButton = Action("Права", "Properties.Rights.Open", nameof(viewModel.ShowRightsCommand), 90); DockPanel.SetDock(rightsButton, Dock.Right); rights.Children.Add(rightsButton);
        rights.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Нажмите кнопку справа, чтобы посмотреть сотрудников, имеющих права на документ", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }, TextBlock.TextProperty));
        var rightsGroup = Group("Имеют права", rights, new Thickness(0, 7, 0, 3)); Grid.SetRow(rightsGroup, 1); layout.Children.Add(rightsGroup);
        var protection = Check("Давать права на документ только при его пересылке", nameof(viewModel.Protected), nameof(viewModel.CanEditProtection), "Properties.Protected");
        protection.Margin = new Thickness(2, 4, 0, 5); Grid.SetRow(protection, 2); layout.Children.Add(protection);
        var audit = new Grid(); audit.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); audit.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); Grid.SetRow(audit, 3); layout.Children.Add(audit);
        var creator = Audit("Документ создал: ", nameof(viewModel.CreatorCaption), "Дата создания: ", "Original.SavedAt", nameof(viewModel.CreatorCardCommand), "Properties.Creator"); audit.Children.Add(creator);
        var editor = Audit("Документ изменил: ", nameof(viewModel.EditorCaption), "Дата изменения: ", "Original.ModifiedAt", nameof(viewModel.EditorCardCommand), "Properties.Editor"); Grid.SetColumn(editor, 1); audit.Children.Add(editor);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 4, 2, 4) }; status.SetBinding(TextBlock.TextProperty, new Binding(nameof(viewModel.Status))); AutomationProperties.SetAutomationId(status, "Properties.Status"); Grid.SetRow(status, 4); layout.Children.Add(status);
        var footer = new DockPanel(); Grid.SetRow(footer, 5); layout.Children.Add(footer);
        var open = Action("Открыть документ", "Properties.OpenDocument", nameof(viewModel.OpenDocumentCommand), 120); DockPanel.SetDock(open, Dock.Left); footer.Children.Add(open);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; footer.Children.Add(actions);
        actions.Children.Add(Action("Обновить", "Properties.Reload", nameof(viewModel.LoadCommand), 85));
        actions.Children.Add(Action("Изменить", "Properties.Edit", nameof(viewModel.EditCommand), 85));
        actions.Children.Add(Action("Подтверждаю", "Properties.Save", nameof(viewModel.SaveCommand), 100));
        var close = DialogCaptions.Static(new Button { Content = "Отмена", Width = 85, Height = 26, Margin = new Thickness(5, 0, 0, 0), IsCancel = true }, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(close, "Properties.Close"); close.Click += (_, _) => Close(); actions.Children.Add(close);
        viewModel.PropertyChanged += Changed; viewModel.Persons.PropertyChanged += PersonsChanged;
        Loaded += (_, _) => initial = InitializeAsync(); IsVisibleChanged += (_, _) => { if (IsVisible) QueuePeople(0); };
        Closed += (_, _) => completion.TrySetResult(new(viewModel.NeedsRefresh, viewModel.PendingMerge));
    }
    /// <summary>Создаёт только исходные верхние левые реквизиты: выбор, необязательное имя, вариант номера и ввод даты.</summary>
    private Grid Requisites()
    {
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new GridLength(64) }); grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < 6; i++) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        void Label(string text, int row) { var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 3, 4) }; Grid.SetRow(label, row); grid.Children.Add(label); }
        void Input(UIElement input, int row, bool span = false) { Grid.SetRow(input, row); Grid.SetColumn(input, span ? 0 : 1); if (span) Grid.SetColumnSpan(input, 2); grid.Children.Add(input); }
        Label("Тип:", 0); var type = new DockPanel { Margin = new Thickness(0, 0, 0, 5) }; var choose = Action("…", "Properties.Type.Choose", nameof(viewModel.ChooseTypeCommand), 28); DockPanel.SetDock(choose, Dock.Right); type.Children.Add(choose);
        // TextBox.Text по умолчанию использует TwoWay даже для элемента только чтения; у этой подписи нет открытого метода установки.
        var typeName = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 30, MaxHeight = 48, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; typeName.SetBinding(TextBox.TextProperty, new Binding(nameof(viewModel.TypeCaption)) { Mode = BindingMode.OneWay }); AutomationProperties.SetAutomationId(typeName, "Properties.Type"); type.Children.Add(typeName); Input(type, 0);
        DialogCaptions.Name(typeName, "Тип документа");
        DialogCaptions.Name(choose, "Выбрать тип документа");
        Input(Check("Документ имеет название, отличное от типа", nameof(viewModel.UseCustomName), nameof(viewModel.CanChooseCustomName), "Properties.UseCustomName"), 1, true);
        var name = new TextBox { TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 34, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 100, Margin = new Thickness(0, 4, 0, 4) }; BindInput(name, nameof(viewModel.Name), nameof(viewModel.CanEditName), "Properties.Name"); Input(name, 2);
        DialogCaptions.Name(name, "Название документа");
        Label("Номер:", 3); var number = new TextBox { MaxLength = 50, Margin = new Thickness(0, 2, 0, 3) }; BindInput(number, nameof(viewModel.Number), nameof(viewModel.CanEditNumber), "Properties.Number"); Input(number, 3);
        DialogCaptions.Name(number, "Номер документа");
        Input(Check("у документа нет номера", nameof(viewModel.NoNumber), nameof(viewModel.CanChooseNoNumber), "Properties.NoNumber"), 4);
        Label("Дата д-та:", 5); var date = new DatePicker { Margin = new Thickness(0, 5, 0, 0), SelectedDateFormat = DatePickerFormat.Short };
        date.SetBinding(DatePicker.SelectedDateProperty, new Binding(nameof(viewModel.Date)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, Converter = new BusinessDate() });
        date.SetBinding(IsEnabledProperty, new Binding(nameof(viewModel.CanEditDate))); AutomationProperties.SetAutomationId(date, "Properties.Date");
        date.DateValidationError += (_, args) => { args.ThrowException = false; viewModel.SetDateInputError(true); };
        date.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((_, _) => { if (string.IsNullOrWhiteSpace(date.Text)) viewModel.Date = null; })); Input(date, 5);
        return grid;
    }
    private static GroupBox Group(string caption, UIElement child, Thickness margin) => new() { Header = caption, Content = child, Padding = new Thickness(7), Margin = margin };
    private static void BindInput(TextBox input, string property, string enabled, string id)
    { input.SetBinding(TextBox.TextProperty, new Binding(property) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }); input.SetBinding(IsEnabledProperty, new Binding(enabled)); AutomationProperties.SetAutomationId(input, id); }
    private static CheckBox Check(string caption, string property, string enabled, string id)
    { var check = new CheckBox { Content = caption, ContentTemplate = LegacyParityVisuals.WrappedCaption(), Margin = new Thickness(0, 3, 0, 3) }; check.SetBinding(CheckBox.IsCheckedProperty, new Binding(property) { Mode = BindingMode.TwoWay }); check.SetBinding(IsEnabledProperty, new Binding(enabled)); AutomationProperties.SetAutomationId(check, id); return check; }
    private static Button Action(string caption, string id, string command, double width)
    { var button = new Button { Content = caption, Width = width, Height = 26, Margin = new Thickness(5, 0, 0, 0) }; button.SetBinding(Button.CommandProperty, new Binding(command)); AutomationProperties.SetAutomationId(button, id); return button; }
    /// <summary>Сохраняет два исходных столбца аудита; ссылка сотрудника открывает только зафиксированную локальную карточку, а не внешний профиль.</summary>
    private static StackPanel Audit(string nameCaption, string name, string dateCaption, string date, string command, string id)
    {
        var panel = new StackPanel { Margin = new Thickness(2) };
        var label = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, TextDecorations = TextDecorations.Underline };
        label.SetBinding(TextBlock.TextProperty, new Binding(name) { StringFormat = nameCaption + "{0}" });
        var link = new Button { Content = label, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent };
        link.SetBinding(Button.CommandProperty, new Binding(command)); AutomationProperties.SetAutomationId(link, id + ".View"); panel.Children.Add(link);
        var timestamp = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }; timestamp.SetBinding(TextBlock.TextProperty, new Binding(date) { Converter = new LocalAuditDate(dateCaption) });
        AutomationProperties.SetAutomationId(timestamp, id + ".Timestamp"); panel.Children.Add(timestamp); return panel;
    }
    private async Task InitializeAsync()
    { await viewModel.LoadCommand.ExecuteAsync(); if (closing) return; await viewModel.LoadLabelsCommand.ExecuteAsync(); QueuePeople(0); }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (closing) return;
        QueuePeople(0);
        if (viewModel.State == DocumentPropertyEditorState.MergeRequested || viewModel.State == DocumentPropertyEditorState.Viewing &&
            viewModel.LastReceipt?.Outcome is DocumentPropertyWriteOutcome.Saved or DocumentPropertyWriteOutcome.Unchanged) Close();
    }
    /// <summary>Объединяет визуальные запросы без таймеров и отдельной бесхозной задачи на каждое изменение черновика.</summary>
    private void QueuePeople(int offset, bool force = false)
    {
        if (closing || !IsVisible || viewModel.Original is not { } original || viewModel.Draft is not { } draft) return;
        if (!force && ReferenceEquals(original, requestedOriginal) && draft.Values.Date == requestedDate &&
            !requestedPeople.IsDefault && requestedPeople.SequenceEqual(draft.EditablePersonIds)) return;
        requestedOriginal = original; requestedDate = draft.Values.Date; requestedPeople = draft.EditablePersonIds; personOffset = offset; personPending = true;
        if (!pumping) { pumping = true; personPump = PumpPeopleAsync(); }
    }
    private async Task PumpPeopleAsync()
    {
        try
        {
            while (personPending && !closing)
            {
                personPending = false;
                if (viewModel.Original is { } original && viewModel.Draft is { } draft)
                    await viewModel.Persons.ShowAsync(original, draft, new(personOffset, 100));
            }
        }
        catch (Exception error) { logger.LogWarning("Property visual viewport failed: {ExceptionType}", error.GetType().Name); }
        finally { pumping = false; }
    }
    private void PersonsChanged(object? sender, PropertyChangedEventArgs args)
    { if (!closing) { personStatus.Text = viewModel.Persons.Status; peoplePrevious.IsEnabled = !viewModel.Persons.IsBusy && personOffset > 0; peopleNext.IsEnabled = !viewModel.Persons.IsBusy && viewModel.Persons.Page?.HasMore == true; } }
    /// <summary>Возвращается после фактического закрытия собственного окна и завершения всех принятых работ редактора и видимой области.</summary>
    internal Task<DocumentPropertiesWindowResult> ShowOwnedAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        try { await viewModel.DisposeAsync(); await initial; await personPump; }
        catch (Exception error) { logger.LogWarning("Property window drain failed: {ExceptionType}", error.GetType().Name); }
        finally { viewModel.PropertyChanged -= Changed; viewModel.Persons.PropertyChanged -= PersonsChanged; await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
    }
    private sealed class BusinessDate : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is DateOnly date ? date.ToDateTime(TimeOnly.MinValue) : null;
        public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is DateTime date ? DateOnly.FromDateTime(date) : null;
    }
    private sealed class LocalAuditDate(string caption) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => caption + DocumentPropertyAuditDisplay.Format(value is DateTime date ? date : null);
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    private sealed class PersonRole : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is byte position && position != 0 ? $"Форма ({position})" : "Выбрано";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    private sealed class PersonValidity : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? "Действует" : value is false ? "Не действует" : "Недоступно";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
