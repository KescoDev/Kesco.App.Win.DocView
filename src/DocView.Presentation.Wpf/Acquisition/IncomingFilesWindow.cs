using System.Collections.Immutable;
using System.Windows;
using System.Windows.Controls;
using DocView.Presentation.Core;
using DocView.Domain;
using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>Отложенный список файлов SystemFolder/Scaner с зафиксированным множественным выбором и явными импортом и отменой.</summary>
public sealed class IncomingFilesWindow : OwnedFeatureWindow
{
    /// <summary>Создаёт исключительное представление входящей папки; открытие окна не начинает импорт и сканирование.</summary>
    public IncomingFilesWindow(AcquisitionViewModel model, Func<ValueTask>? release = null,
        IExternalListProfileStore? profiles = null, LegacyWorkspaceContext context = LegacyWorkspaceContext.SystemFolder)
        : this(model, release, new ExternalListProfileBinding(profiles, context), context) { }
    private IncomingFilesWindow(AcquisitionViewModel model, Func<ValueTask>? release, ExternalListProfileBinding profile, LegacyWorkspaceContext context)
        : base(model, "Приём файлов", "B17.Incoming", async () => { await profile.DisposeAsync(); if (release is not null) await release(); })
    {
        LegacyParityVisuals.Dialog(this);
        IncrementalGrid59? incremental = null;
        var layout = new DockPanel { Margin = new Thickness(8) }; var commands = new WrapPanel();
        commands.Children.Add(FeatureVisuals.Button("Обновить", "B17.Refresh", async () => { await model.RefreshAsync(); incremental?.Retry(); }));
        commands.Children.Add(FeatureVisuals.Button("Предпросмотр", "B17.Preview", model.PreviewAsync));
        var import = FeatureVisuals.Button("Сохранить выбранные", "B17.Import", model.ImportAsync); commands.Children.Add(import);
        var reconcile = FeatureVisuals.Button("Проверить приём", "B17.Reconcile", model.ReconcileImportAsync); commands.Children.Add(reconcile);
        var begin = FeatureVisuals.Button("Новый приём", "B17.NewImport", () => { model.BeginNewImport(); return Task.CompletedTask; }); commands.Children.Add(begin);
        commands.Children.Add(FeatureVisuals.Button("Отмена", "B17.Cancel", () => { model.Cancel(); return Task.CompletedTask; }));
        commands.Children.Add(FeatureVisuals.Button("Закрыть", "B17.Close", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(commands, Dock.Top); layout.Children.Add(commands);
        var status = FeatureUi.Status("B17.Status"); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var preview = new Image { Width = 280, Margin = new Thickness(8), Stretch = System.Windows.Media.Stretch.Uniform };
        System.Windows.Automation.AutomationProperties.SetAutomationId(preview, "B17.PreviewImage");
        DockPanel.SetDock(preview, Dock.Right); layout.Children.Add(preview);
        var list = FeatureVisuals.SourceGrid("B17.Files");
        void Column(string caption, IncomingFileSortField field, string property, double width, bool date = false, bool local = false)
            => list.Columns.Add(new DataGridTextColumn { Header=caption, SortMemberPath=field.ToString(), Width=width,
                Binding=new System.Windows.Data.Binding(property) { StringFormat=date ? "dd.MM.yyyy HH:mm:ss" : null, Converter=local ? new LocalDate59() : null } });
        if (context == LegacyWorkspaceContext.Scaner)
        {
            Column("Время создания местное",IncomingFileSortField.Date,nameof(IncomingFile.DisplayDate),100,true);
            Column("Время изменения",IncomingFileSortField.ChangedDate,nameof(IncomingFile.LastWriteUtc),100,true,true);
            Column("Описание",IncomingFileSortField.Description,nameof(IncomingFile.Description),220);
        }
        else
        {
            Column("Дата",IncomingFileSortField.Date,nameof(IncomingFile.DisplayDate),100,true);
            Column("Имя",IncomingFileSortField.Name,nameof(IncomingFile.RelativeName),100);
        }
        DocumentGridPresentation.Apply(list);
        list.SelectionMode = DataGridSelectionMode.Extended;
        FeatureVisuals.Headers(list);
        bool rendering = false;
        list.SelectionChanged += (_, _) => { if (!rendering && (!model.IsBusy || model.IsAppending)) model.Selected = list.SelectedItems.Cast<IncomingFile>().ToImmutableArray(); };
        list.CanUserSortColumns = model.CanSort;
        list.Sorting += async (_, args) =>
        {
            args.Handled = true; if (model.IsBusy) return;
            if (!Enum.TryParse<IncomingFileSortField>(args.Column.SortMemberPath,out var field)) return;
            await model.SortAsync(new(field, args.Column.SortDirection != System.ComponentModel.ListSortDirection.Ascending));
            foreach (var column in list.Columns) column.SortDirection = null;
            args.Column.SortDirection = model.Sort.Ascending ? System.ComponentModel.ListSortDirection.Ascending : System.ComponentModel.ListSortDirection.Descending;
        };
        var rows = new IncrementalRows59<IncomingFile>(); list.ItemsSource = rows.Items;
        incremental = new(list, () => !model.IsBusy && model.Page?.Continuation is not null,
            () => model.Page?.Items.Length ?? 0, model.LoadMoreAsync, _ => { });
        Closed += (_, _) => incremental.Dispose();
        layout.Children.Add(list); Content = layout;
        IncomingFilePage? shown = null;
        DocView.Imaging.Contracts.PageFrame? shownFrame = null;
        void Update()
        {
            import.IsEnabled = model.CanImport; reconcile.IsEnabled = model.CanReconcileImport; begin.IsEnabled = model.CanBeginNewImport;
            list.IsEnabled = !model.IsBusy || model.IsAppending;
            if (!ReferenceEquals(shown, model.Page))
            {
                shown = model.Page;
                rendering = true;
                try { rows.Set(shown?.Items.ToArray() ?? []); }
                finally { rendering = false; }
            }
            if (!ReferenceEquals(shownFrame, model.Preview)) { shownFrame = model.Preview; preview.Source = shownFrame is null ? null : FeaturePreviewImage.Create(shownFrame); }
            foreach (var file in model.Selected)
                if (shown?.Items.Contains(file) == true && !list.SelectedItems.Contains(file)) list.SelectedItems.Add(file);
            incremental.Update(model.Sort);
        }
        model.PropertyChanged += (_, _) => Update(); Update();
        Loaded += async (_, _) =>
        {
            await profile.InitializeAsync(list, list.Columns.Select(column=>column.SortMemberPath).ToArray());
            model.StartWatching(); await model.RefreshAsync(); if (model.Selected.Length == 1) await model.PreviewAsync();
        };
    }
    private sealed class LocalDate59 : System.Windows.Data.IValueConverter
    {
        public object? Convert(object value,Type targetType,object parameter,System.Globalization.CultureInfo culture) => value is DateTime date ? date.ToLocalTime() : value;
        public object ConvertBack(object value,Type targetType,object parameter,System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }
}
