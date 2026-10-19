using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный LinkedDokumentSearchForm: верхний DocBlock, две строки направления и глубины и унаследованная нижняя область.</summary>
/// <remarks>The injected owned chooser performs reviewed read-only search. Closing cancels/drains it and the caption
/// read before returning a detached patch. No database or XML parsing belongs in this C# visual tree.</remarks>
internal sealed class SearchLinkedDocumentWindow : Window, IOwnedLookupWindow
{
    private readonly SearchLinkedDocumentViewModel controller;
    private readonly Func<Window, string, CancellationToken, Task<DocumentDetails?>> choose;
    private readonly CancellationTokenSource lifetime = new();
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TextBox input = new();
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel basesDepth = new(), resultsDepth = new();
    private IReadOnlyDictionary<string, string>? result;
    private Task childTask = Task.CompletedTask;
    private bool closing, allowClose, choosing, settingText;
    internal SearchLinkedDocumentWindow(SearchEditorOption option, SearchResultsBrowser browser, int employeeId,
        Func<Window, string, CancellationToken, Task<DocumentDetails?>> choose)
    {
        this.choose = choose; controller = new(option, browser, employeeId);
        Title = "Документы связанные с документом";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.Linked.Window");
        var panel = new Canvas { Width = 292, Height = 151, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement control, int x, int y, int width, int height, string id)
        { control.Width = width; control.Height = height; Canvas.SetLeft(control, x); Canvas.SetTop(control, y); AutomationProperties.SetAutomationId(control, id); panel.Children.Add(control); }
        Put(input, 0, 6, 212, 20, "Found.Linked.Text"); input.Text = controller.Caption;
        DialogCaptions.Name(input, "Связанный документ");
        var select = DialogCaptions.Static(new Button { Content = "Выбрать" }, ContentControl.ContentProperty); Put(select, 220, 5, 72, 23, "Found.Linked.Choose");
        var bases = DialogCaptions.Static(new CheckBox { Content = "основания", IsChecked = controller.Draft.Bases }, ContentControl.ContentProperty);
        var results = DialogCaptions.Static(new CheckBox { Content = "вытекающие", IsChecked = controller.Draft.Results }, ContentControl.ContentProperty);
        Put(bases, 8, 32, 96, 24, "Found.Linked.Bases"); Put(results, 8, 72, 104, 24, "Found.Linked.Results");
        Put(basesDepth, 104, 32, 128, 32, "Found.Linked.BasesDepth"); Put(resultsDepth, 104, 72, 128, 32, "Found.Linked.ResultsDepth");
        void Depth(StackPanel group, bool all, string id, Action<bool> set)
        {
            var direct = DialogCaptions.Static(new RadioButton { Content = "непосредственные", Height = 16, GroupName = id, IsChecked = !all }, ContentControl.ContentProperty);
            var every = DialogCaptions.Static(new RadioButton { Content = "все", Height = 16, GroupName = id, IsChecked = all }, ContentControl.ContentProperty);
            AutomationProperties.SetAutomationId(direct, id + ".Direct"); AutomationProperties.SetAutomationId(every, id + ".All");
            direct.Checked += (_, _) => set(false); every.Checked += (_, _) => set(true); group.Children.Add(direct); group.Children.Add(every);
        }
        Depth(basesDepth, controller.Draft.AllBases, "Found.Linked.Bases", value => controller.Draft.AllBases = value);
        Depth(resultsDepth, controller.Draft.AllResults, "Found.Linked.Results", value => controller.Draft.AllResults = value);
        basesDepth.IsEnabled = controller.Draft.Bases; resultsDepth.IsEnabled = controller.Draft.Results;
        RoutedEventHandler basesChanged = (_, _) => basesDepth.IsEnabled = controller.Draft.Bases = bases.IsChecked == true;
        RoutedEventHandler resultsChanged = (_, _) => resultsDepth.IsEnabled = controller.Draft.Results = results.IsChecked == true;
        bases.Checked += basesChanged; bases.Unchecked += basesChanged;
        results.Checked += resultsChanged; results.Unchecked += resultsChanged;
        Put(status, 8, 104, 276, 15, "Found.Linked.Status");
        var ok = new Button { Content = "OK" }; Put(ok, 132, 119, 75, 23, "Found.Linked.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, 212, 119, 75, 23, "Found.Linked.Cancel");
        input.TextChanged += (_, _) => { if (!settingText) controller.CancelName(); };
        input.KeyDown += (_, args) => { if (args.Key == Key.Enter) { args.Handled = true; BeginChoose(); } };
        select.Click += (_, _) => BeginChoose();
        ok.Click += (_, _) => { try { result = controller.Draft.Attributes(); Close(); } catch (ArgumentException error) { SetStatus(error.Message); } };
        cancel.Click += (_, _) => Close(); controller.PropertyChanged += Changed;
        Loaded += async (_, _) => { if (!closing) await controller.LoadNameAsync(); };
        Closed += (_, _) => completion.TrySetResult(result);
    }
    private void BeginChoose()
    { if (closing || choosing) return; controller.CancelName(); choosing = true; IsEnabled = false; childTask = ChooseAsync(input.Text); }
    private async Task ChooseAsync(string text)
    {
        try { var choice = await choose(this, text, lifetime.Token); if (!closing && choice is not null) controller.Choose(choice); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception) { if (!closing) SetStatus("Выбор документа недоступен. Исходное условие сохранено."); }
        finally { choosing = false; if (!closing) IsEnabled = true; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    { if (closing) return; settingText = true; input.Text = controller.Caption; settingText = false; SetStatus(controller.Status); }
    private void SetStatus(string text) { status.Text = text; status.ToolTip = text; }
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; lifetime.Cancel(); controller.PropertyChanged -= Changed;
        foreach (var child in OwnedWindows.Cast<Window>().ToArray()) { if (child is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else child.Close(); }
        var stopped = controller.DisposeAsync().AsTask(); await childTask; await stopped; lifetime.Dispose();
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
