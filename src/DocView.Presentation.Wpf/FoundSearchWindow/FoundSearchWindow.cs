using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Wpf;

/// <summary>Поиск ID и XML с явной проверкой критериев и тремя операциями над сохранёнными найденными документами.</summary>
/// <remarks>MainWindow owns this modeless View. The controller owns all validation, writes, paging and cancellation.
/// Closing drains the controller and owned work child. Optional criterion/saved visuals are constructed lazily;
/// catalog pickers and complete document content belong to B09/B10 rather than WPF search event handlers.</remarks>
internal sealed partial class FoundSearchWindow : Window
{
    private readonly SearchWindowShutdown shutdown;
    private readonly FoundSearchViewModel controller;
    private readonly Func<DocumentWorkViewModel>? documentWorkFactory;
    private readonly Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>? lookupFactory;
    private DocumentWorkWindow? documentWindow;
    private DocumentWorkViewModel? documentOperation;
    private OwnedWindowLifetime? documentWorkLifetime;
    private Task documentWorkObservation = Task.CompletedTask;
    private readonly ILogger logger;
    /// <summary>Передаёт подтверждённые и неопределённые рабочие изменения дочернего окна обновлению архива-владельца при закрытии.</summary>
    internal bool RequiresOwnerRefresh { get; private set; }
    private readonly TextBox codes;
    private readonly TabControl inputTabs;
    private readonly StackPanel reviewHost;
    private readonly TabItem xmlTab;
    private readonly TabItem savedTab;
    private readonly TabItem criteriaTab;
    private string draftXml = "<Options />";
    private bool synchronizingXml;
    private ListBox? savedList;
    private TextBox? savedName;
    private TextBlock? savedStatus;
    private Button? saveQuery, saveAsQuery, renameQuery, deleteQuery, confirmSaved, savedNext, savedPrevious;
    private TextBox? xmlInput;
    private TextBlock? xmlReview;
    private Button? confirmXml, cancelReview;
    private readonly DataGrid results;
    private readonly TextBlock status;
    private readonly TextBlock integrityError;
    private readonly Button replace, intersect, add, refresh, cancel;
    private readonly IncrementalRows59<FoundDocument> visibleRows59 = new();
    private IncrementalGrid59? paging59;
    private bool rendering59;
    private readonly Button removeFound;
    private readonly Button openFound;
    private bool closing;
    internal FoundSearchWindow(FoundSearchViewModel controller, Func<DocumentWorkViewModel>? documentWorkFactory = null,
        Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>? lookupFactory = null, ILogger? logger = null)
    {
        this.controller = controller;
        this.logger = logger ?? NullLogger<FoundSearchWindow>.Instance;
        shutdown = new(CleanupAsync, action => Dispatcher.BeginInvoke(action), Close);
        this.documentWorkFactory = documentWorkFactory;
        this.lookupFactory = lookupFactory;
        LegacyParityVisuals.Dialog(this);
        Title = "Поиск — Найденные";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 900; Height = 760; MinWidth = 700; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Found.Window");
        var layout = new DockPanel { Margin = new Thickness(12) };
        var criteria = new StackPanel(); DockPanel.SetDock(criteria, Dock.Top); layout.Children.Add(criteria);
        inputTabs = new TabControl(); criteria.Children.Add(inputTabs);
        var idPanel = new StackPanel { Margin = new Thickness(4) };
        idPanel.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Коды документов через запятую", Margin = new Thickness(0, 0, 0, 4) }, TextBlock.TextProperty));
        codes = new TextBox { MaxLength = 110000, Padding = new Thickness(4) }; AutomationProperties.SetAutomationId(codes, "Found.Codes"); DialogCaptions.Name(codes, "Поиск документов"); idPanel.Children.Add(codes);
        var idTab = new TabItem { Header = "По кодам", Content = idPanel };
        AutomationProperties.SetAutomationId(idTab, "Found.IdTab"); inputTabs.Items.Add(idTab);
        criteriaTab = new TabItem { Header = "Условия", IsEnabled = controller.SupportsCriteriaEditor };
        AutomationProperties.SetAutomationId(criteriaTab, "Found.CriteriaTab"); inputTabs.Items.Add(criteriaTab);
        xmlTab = new TabItem { Header = "XML-критерии", IsEnabled = controller.SupportsXml };
        AutomationProperties.SetAutomationId(xmlTab, "Found.XmlTab"); inputTabs.Items.Add(xmlTab);
        savedTab = new TabItem { Header = "Сохранённые запросы", IsEnabled = controller.SupportsSavedQueries };
        AutomationProperties.SetAutomationId(savedTab, "Found.SavedTab"); inputTabs.Items.Add(savedTab);
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) }; criteria.Children.Add(actions);
        replace = Button("Новый поиск", "Replace", () => SearchAsync(FoundSearchMode.Replace));
        intersect = Button("Искать в найденных", "Intersect", () => SearchAsync(FoundSearchMode.Intersect));
        add = Button("Добавить к найденным", "Add", () => SearchAsync(FoundSearchMode.Add));
        actions.Children.Add(replace); actions.Children.Add(intersect); actions.Children.Add(add);
        reviewHost = new StackPanel { Visibility = Visibility.Collapsed }; criteria.Children.Add(reviewHost);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }; AutomationProperties.SetAutomationId(status, "Found.Status"); footer.Children.Add(status);
        integrityError = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = InterfaceBrushes.Firebrick, Margin = new Thickness(0, 0, 0, 8) };
        AutomationProperties.SetAutomationId(integrityError, "Found.IntegrityError"); footer.Children.Add(integrityError);
        var navigation = new WrapPanel(); footer.Children.Add(navigation);
        refresh = Button("Обновить", "Refresh", async () => { await controller.RefreshAsync(); paging59?.Retry(); });
        cancel = Button("Отмена операции", "Cancel", () => { controller.Cancel(); return Task.CompletedTask; });
        foreach (var button in new[] { refresh, cancel }) navigation.Children.Add(button);
        removeFound = Button("Удалить из найденных", "RemoveFound", RemoveSelectedAsync);
        navigation.Children.Add(removeFound);
        openFound = Button("Расположения / добавить в работу…", "OpenDocument", OpenSelectedDocumentAsync);
        navigation.Children.Add(openFound);
        navigation.Children.Add(Button("Закрыть", "Close", () => { Close(); return Task.CompletedTask; }));
        results = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, EnableRowVirtualization = true, EnableColumnVirtualization = true, SelectionMode = DataGridSelectionMode.Single };
        DocumentRowSelection60.Apply(results);
        ScrollViewer.SetCanContentScroll(results, true);
        VirtualizingPanel.SetVirtualizationMode(results, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(results, new VirtualizationCacheLength(0));
        AutomationProperties.SetAutomationId(results, "Found.Results");
        results.CanUserSortColumns = false;
        results.ItemsSource = visibleRows59.Items;
        paging59 = new(results, () => !closing && !controller.IsBusy && controller.HasMore,
            () => controller.Items.Count, controller.LoadMoreAsync,
            error => this.logger.LogWarning(error, "Found incremental read failed"));
        var rowStyle = new Style(typeof(DataGridRow));
        rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(FoundDocument.DocumentId)) { StringFormat = "Found.Document.{0}" }));
        results.RowStyle = rowStyle;
        results.SelectionChanged += (_, _) => UpdateState();
        results.MouseDoubleClick += async (_, _) => await OpenSelectedDocumentAsync();
        foreach (var (header, property) in new[] { ("Код", nameof(FoundDocument.DocumentId)), ("Название", nameof(FoundDocument.Title)), ("Тип", nameof(FoundDocument.TypeName)), ("Номер", nameof(FoundDocument.Number)), ("Дата", nameof(FoundDocument.DocumentDate)) })
            results.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property), Width = property == nameof(FoundDocument.Title) ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto });
        layout.Children.Add(results); Content = layout;
        controller.PropertyChanged += Changed;
        Closed += (_, _) => { paging59.Dispose(); shutdown.NotifyClosed(); };
        inputTabs.SelectionChanged += async (_, e) =>
        {
            if (!ReferenceEquals(e.Source, inputTabs)) return;
            controller.InvalidateXmlReview();
            var selectedTab = inputTabs.SelectedItem;
            // Автоматизация интерфейса завершает выбор фокусировкой вкладки. Откладываем загрузку до возврата этой
            // операции; запуск занятой загрузки здесь отключил бы её цель фокуса.
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            if (closing || !ReferenceEquals(inputTabs.SelectedItem, selectedTab)) return;
            if (ReferenceEquals(inputTabs.SelectedItem, xmlTab)) EnsureXmlEditor();
            if (ReferenceEquals(inputTabs.SelectedItem, criteriaTab))
            {
                EnsureCriteriaEditor();
                if (controller.CriteriaDocument is null) await controller.LoadCriteriaAsync(draftXml);
            }
            if (ReferenceEquals(inputTabs.SelectedItem, savedTab))
            {
                bool first = savedList is null; EnsureSavedEditor();
                if (first) await controller.RefreshSavedAsync();
            }
        };
        Loaded += async (_, _) => { codes.Focus(); await controller.RefreshAsync(); };
        UpdateState();
    }
    /// <summary>Создаёт необязательные редактор и проверку XML только при первой активации вкладки без предварительного построения скрытых элементов.</summary>
    private void EnsureXmlEditor()
    {
        if (xmlInput is not null) return;
        var panel = new StackPanel { Margin = new Thickness(4) };
        panel.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Условия поиска: документы, контрагенты, формы, изображения, подписи, сообщения, финансовые операции и связи. Невалидные или неизвестные условия требуют явного подтверждения пропуска.", TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty));
        xmlInput = new TextBox
        {
            AcceptsReturn = true,
            Height = 100,
            MaxLength = 262144,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Text = draftXml
        };
        AutomationProperties.SetAutomationId(xmlInput, "Found.Xml"); panel.Children.Add(xmlInput);
        xmlInput.TextChanged += (_, _) =>
        {
            draftXml = xmlInput.Text;
            if (!synchronizingXml) controller.InvalidateCriteriaEditor();
        };
        xmlTab.Content = panel; UpdateState();
    }
    /// <summary>Строит общие проверку и подтверждение только после анализа, позволяя визуальному и текстовому редакторам подтверждать без смены вкладки.</summary>
    private void EnsureXmlReview()
    {
        if (xmlReview is not null) return;
        xmlReview = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(xmlReview, "Found.XmlReview");
        reviewHost.Children.Add(new ScrollViewer { Content = xmlReview, Height = 80, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var reviewActions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        confirmXml = Button("Подтвердить пропуск условий", "ConfirmXml", controller.ConfirmXmlSearchAsync);
        cancelReview = Button("Отменить подтверждение", "CancelXml", () => { controller.InvalidateXmlReview(); return Task.CompletedTask; });
        reviewActions.Children.Add(confirmXml); reviewActions.Children.Add(cancelReview); reviewHost.Children.Add(reviewActions);
    }
    /// <summary>Передаёт выбранную поверхность ввода и действие; разбор, подтверждение и хранение остаются в контроллере.</summary>
    private Task SearchAsync(FoundSearchMode mode) => !ReferenceEquals(inputTabs.SelectedItem, inputTabs.Items[0])
        ? controller.SearchXmlAsync(draftXml, mode) : controller.SearchAsync(codes.Text, mode);
    /// <summary>Фиксирует идентификатор выбранной строки; контроллер перепроверяет принадлежность текущей странице до записи.</summary>
    private Task RemoveSelectedAsync() => results.SelectedItem is FoundDocument row
        ? controller.RemoveFromFoundAsync(row.DocumentId) : Task.CompletedTask;
    /// <summary>Создаёт элементы сохранённых запросов только имён по запросу; команды жизненного цикла остаются в переносимых MVVM и Application.</summary>
    private void EnsureSavedEditor()
    {
        if (savedList is not null) return;
        var panel = new StackPanel { Margin = new Thickness(4) };
        panel.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Откройте запрос для загрузки условий. Сохранение использует текущие условия поиска.", TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty));
        savedList = new ListBox { Height = 90, DisplayMemberPath = nameof(SavedQuerySummary.Name) };
        ScrollViewer.SetCanContentScroll(savedList, true); VirtualizingPanel.SetIsVirtualizing(savedList, true);
        VirtualizingPanel.SetVirtualizationMode(savedList, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(savedList, new VirtualizationCacheLength(0));
        AutomationProperties.SetAutomationId(savedList, "Found.SavedList"); panel.Children.Add(savedList);
        savedName = new TextBox { MaxLength = 300, Margin = new Thickness(0, 4, 0, 4) };
        AutomationProperties.SetAutomationId(savedName, "Found.SavedName"); panel.Children.Add(savedName);
        savedName.TextChanged += (_, _) => controller.InvalidateSavedConfirmation();
        var actions = new WrapPanel(); panel.Children.Add(actions);
        actions.Children.Add(Button("Открыть", "OpenSaved", async () =>
        {
            if (savedList.SelectedItem is not SavedQuerySummary selected) return;
            await controller.OpenSavedAsync(selected.Id);
            if (controller.OpenedQuery is not { } opened) return;
            savedName.Text = opened.Name; SetDraftXml(opened.Xml); controller.InvalidateCriteriaEditor();
            inputTabs.SelectedItem = controller.SupportsCriteriaEditor ? criteriaTab : xmlTab;
        }));
        actions.Children.Add(Button("Обновить список", "RefreshSaved", () => controller.RefreshSavedAsync()));
        savedPrevious = Button("Назад", "SavedPrevious", () => controller.RefreshSavedAsync(Math.Max(0, controller.SavedOffset - 100)));
        savedNext = Button("Далее", "SavedNext", () => controller.RefreshSavedAsync(checked(controller.SavedOffset + 100)));
        actions.Children.Add(savedPrevious); actions.Children.Add(savedNext);
        var mutations = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) }; panel.Children.Add(mutations);
        saveQuery = Button("Сохранить", "SaveQuery", () => controller.SaveQueryAsync(savedName.Text, draftXml));
        saveAsQuery = Button("Сохранить как", "SaveAsQuery", () => controller.SaveQueryAsync(savedName.Text, draftXml, saveAs: true));
        renameQuery = Button("Переименовать", "RenameQuery", () => controller.SaveQueryAsync(savedName.Text, draftXml, renameOnly: true));
        deleteQuery = Button("Удалить запрос", "DeleteQuery", () => { controller.RequestDeleteSaved(); return Task.CompletedTask; });
        confirmSaved = Button("Подтвердить действие", "ConfirmSaved", controller.ConfirmSavedChangeAsync);
        foreach (var button in new[] { saveQuery, saveAsQuery, renameQuery, deleteQuery, confirmSaved }) mutations.Children.Add(button);
        mutations.Children.Add(Button("Отменить подтверждение", "CancelSaved", () => { controller.InvalidateSavedConfirmation(); return Task.CompletedTask; }));
        savedStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetAutomationId(savedStatus, "Found.SavedStatus"); panel.Children.Add(savedStatus);
        savedTab.Content = panel; UpdateState();
    }
    private Button Button(string caption, string id, Func<Task> action)
    {
        var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 0) });
        AutomationProperties.SetAutomationId(button, "Found." + id);
        button.Click += async (_, _) =>
        {
            if (closing) return;
            try { await action(); }
            catch (Exception error)
            {
                logger.LogError("Search presentation action failed: {ExceptionType}", error.GetType().Name);
                if (!closing) status.Text = "Действие не завершено. Обновите данные.";
            }
        };
        return button;
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => UpdateState();
    private void UpdateState()
    {
        if (rendering59) return;
        rendering59 = true;
        try { visibleRows59.Set(controller.Items); }
        finally { rendering59 = false; }
        paging59?.Update(controller.Items.FirstOrDefault()); status.Text = controller.Status;
        UpdateCriteriaState();
        integrityError.Text = controller.IntegrityError;
        integrityError.Visibility = controller.IntegrityError.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        codes.IsEnabled = !controller.IsBusy;
        // Выбор вкладки включает последующую фокусировку UIA. Не отключаем
        // заголовок до завершения операции; занятыми становятся только изменяемое содержимое и действия.
        // Контроллер владеет заменой чтения и взаимным исключением записей.
        inputTabs.IsEnabled = !closing && documentWindow is null;
        if (xmlInput is not null) xmlInput.IsEnabled = !controller.IsBusy;
        if (controller.XmlReview.Length > 0 || controller.CanConfirmXml) EnsureXmlReview();
        reviewHost.Visibility = controller.XmlReview.Length > 0 || controller.CanConfirmXml ? Visibility.Visible : Visibility.Collapsed;
        if (xmlReview is not null) xmlReview.Text = controller.XmlReview;
        if (confirmXml is not null)
        {
            confirmXml.IsEnabled = controller.CanConfirmXml;
            confirmXml.Content = controller.IsUnrestrictedXmlConfirmation ? "Подтвердить поиск без ограничений" : controller.IsBroadXmlConfirmation ? "Подтвердить широкий поиск" : "Подтвердить пропуск условий";
        }
        if (cancelReview is not null) cancelReview.IsEnabled = controller.CanConfirmXml;
        if (savedList is not null)
        {
            savedList.ItemsSource = controller.SavedItems;
            savedStatus!.Text = controller.SavedStatus;
            savedName!.IsEnabled = !controller.IsBusy;
            saveQuery!.IsEnabled = saveAsQuery!.IsEnabled = !controller.IsBusy && !controller.SavedRequiresReconciliation;
            renameQuery!.IsEnabled = deleteQuery!.IsEnabled = saveQuery.IsEnabled && controller.OpenedQuery is not null;
            confirmSaved!.IsEnabled = controller.CanConfirmSavedChange;
            savedPrevious!.IsEnabled = !controller.IsBusy && controller.SavedOffset > 0;
            savedNext!.IsEnabled = !controller.IsBusy && controller.SavedHasMore;
        }
        replace.IsEnabled = intersect.IsEnabled = add.IsEnabled = controller.CanSearch && documentWindow is null;
        refresh.IsEnabled = !controller.IsBusy;
        cancel.IsEnabled = controller.IsBusy;
        removeFound.IsEnabled = controller.SupportsRemoval && controller.CanSearch && documentWindow is null && results.SelectedItem is FoundDocument;
        openFound.IsEnabled = controller.CanSearch && documentWindow is null && documentWorkFactory is not null && results.SelectedItem is FoundDocument;
    }
    /// <summary>Синхронизирует текстовый XML только после создания поверхности без аннулирования выданного снимка редактора.</summary>
    private void SetDraftXml(string xml)
    {
        draftXml = xml; if (xmlInput is null || xmlInput.Text == xml) return;
        synchronizingXml = true;
        try { xmlInput.Text = xml; }
        finally { synchronizingXml = false; }
    }
    /// <summary>Отменяет контроллер и дожидается его до снятия подписок и разрешения окончательного закрытия.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (!e.Cancel) e.Cancel = !shutdown.RequestClose();
    }
    private async Task CleanupAsync()
    {
        closing = true; IsEnabled = false;
        controller.PropertyChanged -= Changed;
        var drains = OwnedWindows.Cast<Window>().Where(window => window is not DocumentWorkWindow).OfType<IOwnedLookupWindow>()
            .Select<IOwnedLookupWindow, Func<Task>>(picker => picker.CloseOwnedAsync).ToList();
        if (documentWorkLifetime is { } child) drains.Add(async () =>
        { try { await child.CloseAsync(); } finally { await documentWorkObservation; } });
        drains.Add(() => controller.DisposeAsync().AsTask());
        await SearchWindowShutdown.DrainAllAsync(drains.ToArray());
    }
    /// <summary>Ожидается MainWindow до закрытия владельца; включает завершение ребёнка и контроллера и фактическое событие Closed.</summary>
    internal Task CloseOwnedAsync() { if (!closing) Close(); return shutdown.Completion; }
    /// <summary>Фиксирует разрешённый идентификатор текущей страницы и владеет существующей дочерней операцией работы документа.</summary>
    private async Task OpenSelectedDocumentAsync()
    {
        if (closing || !controller.CanSearch || documentWindow is not null || documentWorkFactory is null ||
            results.SelectedItem is not FoundDocument row || !controller.Items.Any(x => x.DocumentId == row.DocumentId)) return;
        int documentId = row.DocumentId;
        var operation = documentWorkFactory(); documentOperation = operation;
        var child = new DocumentWorkWindow(operation, documentId) { Owner = this }; documentWindow = child;
        var lifetime = new OwnedWindowLifetime(() => child.Completion, child.CloseOwnedAsync,
            () => operation.RequiresOwnerRefresh, refresh =>
            {
                RequiresOwnerRefresh |= refresh;
                if (ReferenceEquals(documentWindow, child)) documentWindow = null;
                if (ReferenceEquals(documentOperation, operation)) documentOperation = null;
            }, () => Task.CompletedTask, () => { if (!closing) UpdateState(); });
        documentWorkLifetime = lifetime; documentWorkObservation = ObserveDocumentWorkAsync(lifetime);
        try { child.Show(); }
        catch { try { await lifetime.CloseAsync(); } finally { await documentWorkObservation; } throw; }
        UpdateState();
    }

    /// <summary>Наблюдает задачу фактического закрытия и завершения удержанного немодального ребёнка даже при прямом закрытии пользователем.</summary>
    private async Task ObserveDocumentWorkAsync(OwnedWindowLifetime lifetime)
    {
        try { await lifetime.Completion; }
        catch (Exception error)
        {
            logger.LogError("Search document work lifetime failed: {ExceptionType}", error.GetType().Name);
            if (!closing) status.Text = "Не удалось завершить окно документа. Обновите данные.";
        }
    }
}
