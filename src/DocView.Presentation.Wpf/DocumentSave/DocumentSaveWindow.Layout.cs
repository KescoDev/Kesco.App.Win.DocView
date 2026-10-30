using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentSaveWindow
{
    private readonly CheckBox protection = DialogCaptions.Static(new CheckBox(){ Content = "Давать права на документ только при его пересылке" }, ContentControl.ContentProperty);
    private readonly CheckBox work = DialogCaptions.Static(new CheckBox(){ Content = "Добавить в работу" }, ContentControl.ContentProperty), open = DialogCaptions.Static(new CheckBox(){ Content = "Открыть в новом окне" }, ContentControl.ContentProperty);
    private readonly CheckBox message = DialogCaptions.Static(new CheckBox(){ Content = "Отправить сообщение" }, ContentControl.ContentProperty), template = DialogCaptions.Static(new CheckBox(){ Content = "Использовать в качестве шаблона" }, ContentControl.ContentProperty);
    private readonly CheckBox goTo = DialogCaptions.Static(new CheckBox(){ Content = "Перейти к документу после сохранения" }, ContentControl.ContentProperty), original = DialogCaptions.Static(new CheckBox(){ Content = "Есть оригинал" }, ContentControl.ContentProperty);
    private readonly RadioButton tiff = new() { Content = "TIF", GroupName = "SaveFormat" }, pdf = new() { Content = "PDF", GroupName = "SaveFormat" };
    private ComboBox storage = null!;

    /// <summary>Legacy left column: document type/name/number/date over the selectable person list.</summary>
    private void BuildRequisites(StackPanel left)
    {
        // These are client-DIP constraints from the actual default-font form, not window-chrome offsets.
        var fields = new Grid { Margin = new Thickness(3, 2, 1, 0), VerticalAlignment = VerticalAlignment.Top };
        fields.ColumnDefinitions.Add(new() { Width = new GridLength(70) });
        fields.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        foreach (var height in new double[] { 34, 11, 18, 1, 20, 7, 20, 5, 18, 4, 22 })
            fields.RowDefinitions.Add(new() { Height = new GridLength(height) });
        type.MinWidth = 0; type.Height = 34; type.FontSize = FontSize;
        chooseType.VerticalAlignment = VerticalAlignment.Top; chooseType.Height = 22;
        chooseType.Margin = new Thickness(7, 0, 0, 0); chooseType.FontSize = FontSize;
        back.MinWidth = 66; back.MinHeight = 22; back.VerticalAlignment = VerticalAlignment.Top;
        var typeLine = new DockPanel { Height = 34, MinHeight = 0, MaxHeight = 34, VerticalAlignment = VerticalAlignment.Top }; DockPanel.SetDock(back, Dock.Right); typeLine.Children.Add(back); typeLine.Children.Add(DirectoryField(type, chooseType));
        PlaceRequisite(fields, "Тип:", typeLine, 0, 6, 0);
        customName.FlowDirection = FlowDirection.RightToLeft; // source CheckAlign=MiddleRight
        customName.Margin = new Thickness(22, 0, 0, 0);
        customName.Height = customName.MaxHeight = 18; customName.MinHeight = 0; customName.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetRow(customName, 2); Grid.SetColumnSpan(customName, 2); fields.Children.Add(customName);
        foreach (var text in new[] { name, number }) { text.Height = text.MinHeight = text.MaxHeight = 20; text.VerticalAlignment = VerticalAlignment.Top; text.VerticalContentAlignment = VerticalAlignment.Center; }
        PlaceRequisite(fields, null, name, 4);
        PlaceRequisite(fields, "Номер:", number, 6, 3, 2);
        noNumber.Height = noNumber.MaxHeight = 18; noNumber.MinHeight = 0; noNumber.VerticalAlignment = VerticalAlignment.Top;
        noNumber.Width = 152; noNumber.HorizontalAlignment = HorizontalAlignment.Left;
        PlaceRequisite(fields, null, noNumber, 8);
        date.MinHeight = 0; date.Height = 22; date.FontSize = FontSize;
        // The Calendar consumes Enter after its own selection processing; it must not invoke the owner's default save.
        var calendarStyle = new Style(typeof(Calendar));
        calendarStyle.Setters.Add(new EventSetter(Keyboard.KeyDownEvent, new KeyEventHandler((_, args) =>
        {
            if (args.Key != Key.Enter) return;
            args.Handled = true; date.IsDropDownOpen = false; date.Focus();
        })) { HandledEventsToo = true });
        date.CalendarStyle = calendarStyle;
        PlaceRequisite(fields, "Дата:", date, 10, 6, 2);
        left.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Документ", Content = fields, Padding = new Thickness(0), MinHeight = 186 }, HeaderedContentControl.HeaderProperty));
        var personPanel = BuildPersons();
        left.Children.Add(LegacyPersonGroup.Create(personPanel));
        Id(type, "Type"); Id(name, "Name"); Id(number, "Number"); Id(date, "Date"); Id(customName, "CustomName"); Id(noNumber, "NoNumber"); Id(back, "Back");
        back.Click += (_, _) => model.ReturnToRequisites();
    }

    private static void PlaceRequisite(Grid fields, string? label, FrameworkElement value, int row, double captionTop = 0, double captionLeft = 0)
    {
        if (label is not null)
        {
            var caption = DialogCaptions.Text(label); caption.Margin = new Thickness(captionLeft, captionTop, 0, 0);
            caption.VerticalAlignment = VerticalAlignment.Top; caption.Height = 18;
            Grid.SetRow(caption, row); fields.Children.Add(caption); DialogCaptions.Associate(value, caption, label);
        }
        Grid.SetRow(value, row); Grid.SetColumn(value, 1); fields.Children.Add(value);
    }

    /// <summary>Uses documented DatePicker template parts; selection, text validation and calendar behavior stay native.</summary>
    private void PresentBlankDateInput()
    {
        date.ApplyTemplate();
        if (date.Template?.FindName("PART_TextBox", date) is not DatePickerTextBox text) return;
        text.FontFamily = FontFamily; text.FontSize = FontSize; text.ApplyTemplate();
        if (text.Template?.FindName("PART_Watermark", text) is FrameworkElement watermark)
            watermark.Visibility = Visibility.Collapsed;
    }
    /// <summary>Legacy expanded right groups and lower choices; unsupported fixture actions stay disabled.</summary>
    private void BuildArchiveOptions(StackPanel left, StackPanel right, IReadOnlyList<LookupEntry> storages)
    {
        description.MinHeight = 62; description.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Id(description, "Description");
        right.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Описание", Content = description }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        var image = new StackPanel { Margin = new Thickness(6) };
        Id(received, "ReceivedAt"); image.Children.Add(received); image.Children.Add(original);
        storage = Choices(storages); Id(storage, "OriginalStorage"); image.Children.Add(Line("Хранилище:", DirectoryField(storage, chooseStorage)));
        var source = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        pick.Command = model.PickSourceCommand; DockPanel.SetDock(pick, Dock.Right); source.Children.Add(pick);
        var formats = new StackPanel { Orientation = Orientation.Horizontal }; tiff.Margin = new Thickness(0, 4, 12, 0); pdf.Margin = new Thickness(0, 4, 0, 0);
        formats.Children.Add(tiff); formats.Children.Add(pdf); source.Children.Add(formats); image.Children.Add(source);
        right.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Изображение", Content = image, Margin = new Thickness(0, 3, 0, 0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        // Link target selection needs an explicitly composed current-target interaction; an empty click cannot grant it.
        var links = new ListBox { IsEnabled = false, MinHeight = 95 }; Virtualize(links); Id(links, "Links");
        right.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Связи", Content = links, Margin = new Thickness(0, 3, 0, 0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        foreach (var check in new[] { protection, work, open, message, template, goTo }) { check.Margin = new Thickness(5, 3, 0, 0); options.Children.Add(check); }
        left.Children.Add(options);
        var main = DialogCaptions.Static(new CheckBox { Content = "Сделать основным", IsChecked = true, IsEnabled = false, Margin = new Thickness(5, 3, 0, 0) }, ContentControl.ContentProperty);
        options.Children.Insert(0, main); Id(main, "Main");
        Id(protection, "Protection"); Id(work, "Work"); Id(open, "Open"); Id(message, "Message"); Id(template, "Template"); Id(goTo, "Navigate");
        Id(original, "Original"); Id(pick, "PickSource"); Id(tiff, "Tiff"); Id(pdf, "Pdf");
        void Change(ToggleButton toggle, Action<bool> action)
        { toggle.Checked += (_, _) => { if (!changing) action(true); }; toggle.Unchecked += (_, _) => { if (!changing) action(false); }; }
        Change(protection, model.UpdateProtection);
        Change(work, model.ChooseAddToWork);
        Change(open, model.ChooseOpenInNewWindow);
        Change(message, model.ChooseSendMessage);
        Change(template, model.ChooseRememberTemplate);
        Change(goTo, model.ChooseOpenSaved);
        // Zero is the server's no-original sentinel, not a selectable paper-original identity.
        Change(original, value => { model.ChooseOriginalStorage(value && storage.SelectedValue is int id && id > 0 ? id : null); Render(); });
        storage.SelectionChanged += (_, _) => { if (!changing && original.IsChecked == true) model.ChooseOriginalStorage(storage.SelectedValue is int id && id > 0 ? id : null); };
        tiff.Checked += (_, _) => { if (!changing) model.ChooseFormat(EditingOutputFormat.Tiff); };
        pdf.Checked += (_, _) => { if (!changing) model.ChooseFormat(EditingOutputFormat.Pdf); };
    }

    private static FrameworkElement Line(string label, FrameworkElement value)
    {
        var line = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        line.ColumnDefinitions.Add(new() { Width = new GridLength(70) }); line.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        var caption = DialogCaptions.Text(label); caption.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(caption); if (label.Length > 0) DialogCaptions.Associate(value, caption, label);
        Grid.SetColumn(value, 1); line.Children.Add(value); return line;
    }

    /// <summary>Projects immutable portable state; guarded writes prevent bindings/selection refresh from inventing new input.</summary>
    private void Render()
    {
        if (changing) return;
        changing = true;
        try
        {
            var ready = model.RequisitesAccepted;
            var expanded = ready || model.State is DocView.Presentation.Core.DocumentSaveDialogState.ReconciliationRequired or DocView.Presentation.Core.DocumentSaveDialogState.Recovering;
            SizeToContent = expanded ? SizeToContent.Height : SizeToContent.WidthAndHeight;
            root.Width = expanded ? double.NaN : 297 + 4 + 18;
            if (expanded) Width = 735;
            body.ColumnDefinitions[0].Width = new GridLength(expanded ? 326 : 297);
            body.Margin = expanded ? new Thickness(6, 6, 6, 0) : new Thickness(4, 0, 18, 0);
            footer.Margin = expanded ? new Thickness(6) : new Thickness(4, 20, 10, 11);
            body.ColumnDefinitions[1].Width = ready ? new GridLength(371) : new GridLength(0);
            right.Visibility = options.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
            PreserveSelectedRows();
            type.SelectedValue = model.Input.Values.TypeId; name.Text = model.Input.Values.Name; number.Text = model.Input.Values.Number;
            customName.IsChecked = model.Input.UseCustomName; noNumber.IsChecked = model.Input.NoNumber;
            date.SelectedDate = model.Input.Values.Date?.ToDateTime(TimeOnly.MinValue);
            if (IsLoaded) PresentBlankDateInput();
            RenderPersons();
            type.IsEnabled = date.IsEnabled = people.IsEnabled = noNumber.IsEnabled = model.CanEditRequisites;
            customName.IsEnabled = model.CanEditRequisites && model.Input.Values.TypeId > 0 && model.TypeOptions?.HasCustomName == true;
            chooseType.IsEnabled = model.CanEditRequisites;
            chooseType.Visibility = directoryPicker is not null && !ready ? Visibility.Visible : Visibility.Collapsed;
            name.IsEnabled = model.CanEditRequisites && model.Input.UseCustomName && model.TypeOptions?.HasCustomName != false;
            number.IsEnabled = model.CanEditRequisites && !model.Input.NoNumber;
            back.Visibility = ready ? Visibility.Visible : Visibility.Collapsed; back.IsEnabled = model.CanEdit;
            description.Text = model.Input.Values.Description; description.IsEnabled = protection.IsEnabled = model.CanEdit && ready;
            protection.IsChecked = model.Input.Values.Protected;
            received.Text = model.FaxTransferEndedAt is { } receivedAt ? $"Дата поступления: {receivedAt:dd.MM.yyyy HH:mm}" : "";
            pick.Visibility = model.UsesEditingSource || model.UsesAcquiredFaxSource || model.UsesCapturedSource ? Visibility.Collapsed : Visibility.Visible;
            tiff.IsChecked = model.Format == EditingOutputFormat.Tiff; pdf.IsChecked = model.Format == EditingOutputFormat.Pdf;
            tiff.IsEnabled = pdf.IsEnabled = original.IsEnabled = model.CanEdit;
            storage.SelectedValue = model.OriginalStorageId; storage.IsEnabled = model.CanEdit && original.IsChecked == true;
            chooseStorage.IsEnabled = model.CanEdit;
            if (model.OriginalStorageId is not null) original.IsChecked = true;
            work.IsChecked = model.PostSave?.Choices.AddToWork == true; open.IsChecked = model.PostSave?.OpenInNewWindow == true;
            message.IsChecked = model.PostSave?.Choices.SendMessage == true;
            template.IsChecked = model.PostSave?.RememberTemplate == true; goTo.IsChecked = model.PostSave?.Choices.OpenSaved == true;
            work.IsEnabled = ready && model.CanEdit && model.PostSave is { ContinueOnDesktop: true };
            open.IsEnabled = ready && model.CanChooseOpenInNewWindow;
            message.IsEnabled = ready && model.CanChooseSendMessage && model.PostSave is { ContinueOnDesktop: true };
            goTo.IsEnabled = ready && model.CanChooseOpenSaved && model.PostSave is { ContinueOnDesktop: true };
            template.IsEnabled = ready && model.CanChooseRememberTemplate;
            message.Visibility = model.PostSave?.Choices.CanChooseMessage == true ? Visibility.Visible : Visibility.Collapsed;
            status.Text = model.Status;
            recovery.Visibility = model.State is DocView.Presentation.Core.DocumentSaveDialogState.ReconciliationRequired or DocView.Presentation.Core.DocumentSaveDialogState.Recovering ? Visibility.Visible : Visibility.Collapsed;
            accept.Content = model.State is DocView.Presentation.Core.DocumentSaveDialogState.Completed or DocView.Presentation.Core.DocumentSaveDialogState.Captured ? "Закрыть" : "OK";
            accept.IsEnabled = !personPublicationPending &&
                (model.State is DocView.Presentation.Core.DocumentSaveDialogState.Completed or DocView.Presentation.Core.DocumentSaveDialogState.Captured ||
                (ready ? model.SaveCommand.CanExecute(null) && (original.IsChecked != true || model.OriginalStorageId is not null) : model.ReviewRequisitesCommand.CanExecute(null)));
            if (ready && original.IsChecked == true && model.OriginalStorageId is null) status.Text = "Выберите хранилище оригинала.";
        }
        finally { changing = false; }
        if (model.State == DocView.Presentation.Core.DocumentSaveDialogState.Completed &&
            model.Result is { FollowUpIssues.IsEmpty: true } && IsVisible && !closing) Close();
    }
}
