using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentSaveWindow
{
    private readonly TextBox personInput = new() { MaxLength = 4000 };
    private readonly ListBox personHints = new() { DisplayMemberPath = nameof(LookupEntry.Caption), MaxHeight = 200 };
    private readonly Button findAllPersons = new() { Content = "Найти всех" }, removePersons = new() { Content = "Удалить" };
    private readonly Popup personHintsPopup = new() { Placement = PlacementMode.Bottom, StaysOpen = false };
    private SearchPersonEditorViewModel? personEditor;
    private IReadOnlyList<LookupEntry> localPersons = [];
    private readonly Dictionary<int, LookupEntry> personCaptions = [];
    private Task personInteraction = Task.CompletedTask;
    private bool choosingPerson;
    // A Find/picker intent owns this gate only until its accepted IDs reach the document draft.
    // Recent-use history can remain in flight after publication without blocking Review.
    private bool personPublicationPending;

    /// <summary>Source PersonBlock layout over the actual selected identities and bounded recent-person workflow.</summary>
    private FrameworkElement BuildPersons()
    {
        localPersons = people.Items.Cast<LookupEntry>().ToArray();
        foreach (var row in localPersons) personCaptions[row.Id] = row;
        personEditor = directories?.CreatePersonEditor();
        // Actual PersonBlock client is 291x106 at the default font. Its group owns the outer inset.
        var panel = new Grid();
        panel.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        panel.ColumnDefinitions.Add(new() { Width = new GridLength(76) });
        foreach (double height in new double[] { 22, 7, 22, 10, 21, 24 }) panel.RowDefinitions.Add(new() { Height = new GridLength(height) });
        personInput.Height = 20; personInput.Margin = new Thickness(0, 2, 4, 0); panel.Children.Add(personInput);
        people.MinHeight = 0; people.MaxHeight = double.PositiveInfinity; people.Height = double.NaN;
        people.Margin = new Thickness(0, 3, 4, 4); Grid.SetRow(people, 1); Grid.SetRowSpan(people, 5); panel.Children.Add(people);
        void Button(Button button, int row, string caption, string id)
        {
            button.Content = caption; button.MinWidth = 0; button.MinHeight = 0; button.Width = 74; button.Height = row == 4 ? 21 : 22;
            button.Padding = new Thickness(1, 0, 1, 0); button.VerticalAlignment = VerticalAlignment.Top;
            button.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetRow(button, row); Grid.SetColumn(button, 1); panel.Children.Add(button); Id(button, id);
        }
        Button(choosePersons, 0, "Найти…", "ChoosePersons"); Button(findAllPersons, 2, "Найти всех", "FindAllPersons"); Button(removePersons, 4, "Удалить", "RemovePersons");
        Id(personInput, "PersonInput"); Id(personHints, "PersonHints"); Virtualize(personHints);
        personHintsPopup.PlacementTarget = personInput;
        personHintsPopup.Child = new Border { Background = InterfaceBrushes.Window, BorderBrush = InterfaceBrushes.ActiveBorder, BorderThickness = new Thickness(1), Child = personHints };
        personInput.TextChanged += async (_, _) =>
        {
            if (closing || choosingPerson || changing) return;
            if (personEditor is not null) await personEditor.InputAsync(personInput.Text);
            else { personHints.ItemsSource = localPersons.Where(x => x.Caption.Contains(personInput.Text, StringComparison.CurrentCultureIgnoreCase)).Take(10).ToArray(); personHintsPopup.IsOpen = personInput.Text.Length > 0 && personHints.Items.Count > 0; }
        };
        personInput.PreviewKeyDown += async (_, args) =>
        {
            if (args.Key == Key.Enter) { args.Handled = true; await FindPersonsAsync(); }
            else if (args.Key == Key.Down && personHintsPopup.IsOpen) { args.Handled = true; personHints.Focus(); personHints.SelectedIndex = 0; }
        };
        personHints.MouseDoubleClick += async (_, _) => await ChoosePersonHintAsync();
        personHints.PreviewKeyDown += async (_, args) => { if (args.Key == Key.Enter) { args.Handled = true; await ChoosePersonHintAsync(); } };
        findAllPersons.Click += async (_, _) => await ChooseAllPersonsAsync();
        people.SelectionChanged += (_, _) => { if (!changing) RenderPersonActions(); };
        var personMenu = new ContextMenu(); var copy = new MenuItem { Header = "Копировать название лица (Ctrl+C)" }; personMenu.Items.Add(copy); people.ContextMenu = personMenu;
        personMenu.Opened += (_, _) => { copy.IsEnabled = people.SelectedItems.Count == 1; if (!copy.IsEnabled) personMenu.IsOpen = false; };
        copy.Click += (_, _) => CopyPersonCaption();
        people.PreviewKeyDown += (_, args) => { if (args.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && people.SelectedItems.Count == 1) { args.Handled = true; CopyPersonCaption(); } };
        removePersons.Click += (_, _) =>
        {
            if (!model.CanEditRequisites || choosingPerson) return;
            var removed = people.SelectedItems.Cast<LookupEntry>().Select(x => x.Id).ToHashSet();
            model.UpdateInput(model.Input with { EditablePersonIds = [.. model.Input.EditablePersonIds.Where(id => !removed.Contains(id))] });
        };
        if (personEditor is not null) personEditor.PropertyChanged += PersonHintsChanged;
        return panel;
    }

    private void PersonHintsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (closing || personEditor is null) return;
        personHints.ItemsSource = personEditor.Candidates;
        personHintsPopup.IsOpen = !choosingPerson && !personEditor.HintsBusy && !personEditor.HasMore && personEditor.Candidates.Count > 1 && personInput.IsKeyboardFocusWithin;
        RenderPersonActions();
    }
    private Task FindPersonsAsync() => TrackPersonAsync(async () =>
    {
        if (personEditor is null)
        {
            var matches = localPersons.Where(x => x.Caption.Contains(personInput.Text, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            if (matches.Length == 1) PublishPersons([matches[0]], replace: false); else { personHints.ItemsSource = matches; personHintsPopup.IsOpen = matches.Length > 0; }
            return;
        }
        await personEditor.InputAsync(personInput.Text);
        if (closing) return;
        if (!personEditor.HasMore && personEditor.Candidates.Count == 1)
        {
            var row = personEditor.Candidates[0];
            if (model.Input.EditablePersonIds.Contains(row.Id)) { ClearPersonInput(); return; }
            await AcceptPersonsAsync([row], replace: false, fromHint: true);
        }
        else if (personEditor.HasMore || personEditor.Candidates.Count == 0) await PickPersonsAsync();
        else personHintsPopup.IsOpen = true;
    });
    private Task ChoosePersonHintAsync() => TrackPersonAsync(async () =>
    {
        if (personHints.SelectedItem is not LookupEntry row) return;
        if (model.Input.EditablePersonIds.Contains(row.Id)) { ClearPersonInput(); return; }
        await AcceptPersonsAsync([row], replace: false, fromHint: true);
    });
    private Task ChooseAllPersonsAsync() => TrackPersonAsync(PickPersonsAsync);
    private async Task PickPersonsAsync()
    {
        personEditor?.CancelHints(); personHintsPopup.IsOpen = false;
        if (directoryPicker is null) { personHints.ItemsSource = localPersons; personHintsPopup.IsOpen = localPersons.Count > 0; return; }
        var selected = await directoryPicker.PersonsAsync(model.Input.EditablePersonIds);
        if (selected is null || closing || !model.CanEditRequisites) return;
        await AcceptPersonsAsync(selected, replace: true, fromHint: false);
    }
    /// <summary>Commits a synchronously admitted choice before awaiting its independent recent-use history.</summary>
    private async Task AcceptPersonsAsync(IReadOnlyList<LookupEntry> selected, bool replace, bool fromHint)
    {
        if (closing || !model.CanEditRequisites) return;
        var added = selected.DistinctBy(row => row.Id).Where(row => !model.Input.EditablePersonIds.Contains(row.Id)).ToArray();
        Task history = Task.CompletedTask;
        if (personEditor is not null && added.Length > 0)
        {
            if (personEditor.IsBusy || personEditor.HasHiddenConstraints) return;
            if (fromHint && (added.Length != 1 || personEditor.HintsBusy || !personEditor.Candidates.Contains(added[0]))) return;
            // These APIs validate/enqueue synchronously; their returned Task additionally awaits history.
            // Keep the publication gate closed through admission, including a synchronous provider callback.
            history = fromHint ? personEditor.ChooseHintAsync(added[0]) : personEditor.AddAsync(added);
        }
        PublishPersons(selected, replace);
        personPublicationPending = false;
        Render();
        await history;
        // History failure/status never removes the committed IDs or rebases a reviewed document.
        if (!closing && model.CanEditRequisites && personEditor?.Status is { Length: > 0 } message) status.Text = message;
    }
    private Task TrackPersonAsync(Func<Task> action)
    {
        if (closing || !model.CanEditRequisites || choosingPerson || personEditor?.IsBusy == true) return Task.CompletedTask;
        choosingPerson = personPublicationPending = true; Render(); personInteraction = RunAsync(); return personInteraction;
        async Task RunAsync()
        {
            string? failureMessage = null;
            try { await action(); }
            catch (OperationCanceledException) when (closing) { }
            catch (Exception) { failureMessage = "Справочник лиц недоступен. Выбранные лица сохранены."; }
            finally
            {
                choosingPerson = personPublicationPending = false;
                if (!closing)
                {
                    Render();
                    if (model.CanEditRequisites)
                    {
                        if ((failureMessage ?? personEditor?.Status) is { Length: > 0 } message) status.Text = message;
                        personInput.Focus();
                    }
                }
            }
        }
    }
    private void PublishPersons(IReadOnlyList<LookupEntry> selected, bool replace)
    {
        if (closing || !model.CanEditRequisites) return;
        foreach (var row in selected) personCaptions[row.Id] = row;
        var selectedIds = selected.Select(row => row.Id).ToHashSet();
        var ids = replace ? model.Input.EditablePersonIds.Where(selectedIds.Contains).Concat(selected.Select(row => row.Id))
            : model.Input.EditablePersonIds.Concat(selected.Select(row => row.Id));
        model.UpdateInput(model.Input with { EditablePersonIds = [.. ids.Distinct()] });
        ClearPersonInput();
        if (personEditor?.Status is { Length: > 0 } message) status.Text = message;
    }
    private void ClearPersonInput()
    { personEditor?.CancelHints(); personHintsPopup.IsOpen = false; personInput.Clear(); }
    private void CopyPersonCaption()
    {
        if (people.SelectedItems.Count != 1 || people.SelectedItem is not LookupEntry row || string.IsNullOrEmpty(row.Caption)) return;
        try { Clipboard.SetText(row.Caption); }
        catch (System.Runtime.InteropServices.COMException) { status.Text = "Буфер обмена недоступен. Повторите копирование."; }
    }
    private void RenderPersons()
    {
        foreach (var row in people.Items.Cast<LookupEntry>()) personCaptions[row.Id] = row;
        var ids = model.Input.EditablePersonIds;
        if (!people.Items.Cast<LookupEntry>().Select(x => x.Id).SequenceEqual(ids))
            people.ItemsSource = ids.Select(id => personCaptions.GetValueOrDefault(id) ?? PagedSaveDirectoryViewModel.Unresolved(id)).ToArray();
        RenderPersonActions();
    }
    private void RenderPersonActions()
    {
        bool enabled = model.CanEditRequisites && !choosingPerson && personEditor?.IsBusy != true;
        personInput.IsEnabled = choosePersons.IsEnabled = findAllPersons.IsEnabled = enabled;
        removePersons.IsEnabled = enabled && people.SelectedItems.Count > 0;
        choosePersons.Visibility = Visibility.Visible;
    }
}
