using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Lazy external folder navigator retaining the actual source feature windows and their own capabilities.</summary>
internal sealed class ExternalFoldersWindow : OwnedFeatureWindow
{
    internal ExternalFoldersWindow(ExternalContextProjection model, string caption, Func<ValueTask>? release = null)
        : base(model, caption, "Archive.ExternalFolders", release)
    {
        LegacyParityVisuals.Dialog(this);
        var layout = new DockPanel { Margin = new Thickness(8) }; var commands = new WrapPanel();
        var refresh = FeatureVisuals.Button("Обновить (F5)", "External.Refresh", model.RefreshAsync);
        var back = FeatureVisuals.Button("Назад", "External.Back", model.BackAsync);
        var next = FeatureVisuals.Button("Следующие папки", "External.Next", model.NextAsync);
        var navigate = FeatureVisuals.Button("Войти в подпапку", "External.Navigate", model.NavigateAsync);
        var open = FeatureVisuals.Button("Открыть файлы", "External.Open", model.OpenAsync);
        commands.Children.Add(refresh); commands.Children.Add(back); commands.Children.Add(next); commands.Children.Add(navigate); commands.Children.Add(open);
        commands.Children.Add(FeatureVisuals.Button("Отмена", "External.Cancel", () => { model.Cancel(); return Task.CompletedTask; }));
        commands.Children.Add(FeatureVisuals.Button("Закрыть", "External.Close", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(commands, Dock.Top); layout.Children.Add(commands);
        var status = FeatureUi.Status("External.Status"); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var list = FeatureVisuals.SourceGrid("External.Folders", ("Папка", nameof(ExternalContextEntry.Caption)));
        list.SelectionMode = DataGridSelectionMode.Single;
        list.SelectionChanged += (_, _) => { if (!model.IsBusy) model.Selected = list.SelectedItem as ExternalContextEntry; };
        list.MouseDoubleClick += async (_, _) => { if (model.CanNavigate) await model.NavigateAsync(); else if (model.CanOpen) await model.OpenAsync(); };
        layout.Children.Add(list); Content = layout;
        ExternalContextPage? shown = null;
        void Update()
        {
            back.IsEnabled = model.CanBack; next.IsEnabled = model.CanNext; open.IsEnabled = model.CanOpen;
            navigate.IsEnabled = model.CanNavigate; refresh.IsEnabled = !model.IsBusy; list.IsEnabled = !model.IsBusy;
            if (!ReferenceEquals(shown, model.Page)) { shown = model.Page; list.UnselectAll(); list.ItemsSource = shown?.Items; }
        }
        model.PropertyChanged += (_, _) => Update(); Update();
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.F5) { e.Handled = true; await model.RefreshAsync(); }
            else if (e.Key == Key.Back && Keyboard.Modifiers == ModifierKeys.Alt) { e.Handled = true; await model.BackAsync(); }
        };
        Loaded += async (_, _) => await model.RefreshAsync();
    }
}
