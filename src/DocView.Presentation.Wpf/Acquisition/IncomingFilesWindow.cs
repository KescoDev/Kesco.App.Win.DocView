using System.Collections.Immutable;
using System.Windows;
using System.Windows.Controls;
using DocView.Presentation.Core;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Lazy SystemFolder/Scaner file list with captured multi-selection and explicit import/cancel.</summary>
public sealed class IncomingFilesWindow : OwnedFeatureWindow
{
    /// <summary>Creates an exclusive incoming-folder view; opening the window does not initiate import or scanning.</summary>
    public IncomingFilesWindow(AcquisitionViewModel model, Func<ValueTask>? release = null) : base(model, "Приём файлов", "B17.Incoming", release)
    {
        LegacyParityVisuals.Dialog(this);
        var layout = new DockPanel { Margin = new Thickness(8) }; var commands = new WrapPanel();
        commands.Children.Add(FeatureUi.Button("Обновить", "B17.Refresh", () => model.RefreshAsync()));
        commands.Children.Add(FeatureUi.Button("Далее", "B17.Next", () => model.Page?.Continuation is { } next ? model.RefreshAsync(next) : Task.CompletedTask));
        commands.Children.Add(FeatureUi.Button("Предпросмотр", "B17.Preview", model.PreviewAsync));
        var import = FeatureUi.Button("Сохранить выбранные", "B17.Import", model.ImportAsync); commands.Children.Add(import);
        var reconcile = FeatureUi.Button("Проверить приём", "B17.Reconcile", model.ReconcileImportAsync); commands.Children.Add(reconcile);
        var begin = FeatureUi.Button("Новый приём", "B17.NewImport", () => { model.BeginNewImport(); return Task.CompletedTask; }); commands.Children.Add(begin);
        commands.Children.Add(FeatureUi.Button("Отмена", "B17.Cancel", () => { model.Cancel(); return Task.CompletedTask; }));
        commands.Children.Add(FeatureUi.Button("Закрыть", "B17.Close", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(commands, Dock.Top); layout.Children.Add(commands);
        var status = FeatureUi.Status("B17.Status"); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var preview = new Image { Width = 280, Margin = new Thickness(8), Stretch = System.Windows.Media.Stretch.Uniform };
        System.Windows.Automation.AutomationProperties.SetAutomationId(preview, "B17.PreviewImage");
        DockPanel.SetDock(preview, Dock.Right); layout.Children.Add(preview);
        var list = FeatureUi.Grid("B17.Files", ("Дата сканирования / создания", nameof(IncomingFile.DisplayDate)),
            ("Описание", nameof(IncomingFile.Description)), ("Файл", nameof(IncomingFile.RelativeName)));
        list.SelectionMode = DataGridSelectionMode.Extended;
        FeatureVisuals.Headers(list);
        list.SelectionChanged += (_, _) => { if (!model.IsBusy) model.Selected = list.SelectedItems.Cast<IncomingFile>().ToImmutableArray(); };
        layout.Children.Add(list); Content = layout;
        IncomingFilePage? shown = null;
        DocView.Imaging.Contracts.PageFrame? shownFrame = null;
        void Update()
        {
            import.IsEnabled = model.CanImport; reconcile.IsEnabled = model.CanReconcileImport; begin.IsEnabled = model.CanBeginNewImport;
            list.IsEnabled = !model.IsBusy;
            if (!ReferenceEquals(shown, model.Page))
            {
                shown = model.Page;
                // Equal immutable rows can survive an ItemsSource replacement; mirror the VM's cleared selection.
                list.UnselectAll(); list.ItemsSource = shown?.Items;
            }
            if (!ReferenceEquals(shownFrame, model.Preview)) { shownFrame = model.Preview; preview.Source = shownFrame is null ? null : FeaturePreviewImage.Create(shownFrame); }
        }
        model.PropertyChanged += (_, _) => Update(); Update();
        Loaded += async (_, _) => { model.StartWatching(); await model.RefreshAsync(); };
    }
}
