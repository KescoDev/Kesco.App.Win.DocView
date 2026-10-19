using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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

    /// <summary>Прежний левый столбец: тип, имя, номер и дата документа над выбираемым списком лиц.</summary>
    private void BuildRequisites(StackPanel left)
    {
        var fields = new StackPanel { Margin = new Thickness(6) };
        var typeLine = new DockPanel(); DockPanel.SetDock(back, Dock.Right); typeLine.Children.Add(back); typeLine.Children.Add(DirectoryField(type, chooseType));
        fields.Children.Add(Line("Тип:", typeLine)); fields.Children.Add(customName);
        fields.Children.Add(Line("", name)); fields.Children.Add(Line("Номер:", number)); fields.Children.Add(Line("", noNumber)); fields.Children.Add(Line("Дата:", date));
        left.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Документ", Content = fields, MinHeight = 197 }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        var personPanel = new DockPanel(); DockPanel.SetDock(choosePersons, Dock.Bottom); personPanel.Children.Add(choosePersons); personPanel.Children.Add(people);
        left.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Лица", Content = personPanel, Margin = new Thickness(0, 3, 0, 0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        Id(type, "Type"); Id(name, "Name"); Id(number, "Number"); Id(date, "Date"); Id(customName, "CustomName"); Id(noNumber, "NoNumber"); Id(back, "Back");
        back.Click += (_, _) => model.ReturnToRequisites();
    }

    /// <summary>Прежние раскрытые правые группы и нижний выбор; неподдерживаемые тестовые действия остаются отключёнными.</summary>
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
        // Выбор цели связи требует явно включённого в композицию взаимодействия с текущей целью; пустой щелчок его не разрешает.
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
        // Ноль — серверный признак отсутствия оригинала, не доступный для выбора идентификатор бумажного оригинала.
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

    /// <summary>Отображает неизменное переносимое состояние; защищённые присваивания не дают привязкам и обновлению выбора выдумать новый ввод.</summary>
    private void Render()
    {
        if (changing) return;
        changing = true;
        try
        {
            var ready = model.RequisitesAccepted;
            Width = ready || model.State is DocView.Presentation.Core.DocumentSaveDialogState.ReconciliationRequired or DocView.Presentation.Core.DocumentSaveDialogState.Recovering ? 735 : 358;
            body.ColumnDefinitions[1].Width = ready ? new GridLength(371) : new GridLength(0);
            right.Visibility = options.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
            PreserveSelectedRows();
            type.SelectedValue = model.Input.Values.TypeId; name.Text = model.Input.Values.Name; number.Text = model.Input.Values.Number;
            customName.IsChecked = model.Input.UseCustomName; noNumber.IsChecked = model.Input.NoNumber;
            date.SelectedDate = model.Input.Values.Date?.ToDateTime(TimeOnly.MinValue);
            foreach (var entry in people.Items.Cast<LookupEntry>())
            {
                bool selected = model.Input.EditablePersonIds.Contains(entry.Id);
                if (selected && !people.SelectedItems.Contains(entry)) people.SelectedItems.Add(entry);
                else if (!selected && people.SelectedItems.Contains(entry)) people.SelectedItems.Remove(entry);
            }
            type.IsEnabled = date.IsEnabled = people.IsEnabled = customName.IsEnabled = noNumber.IsEnabled = model.CanEditRequisites;
            chooseType.IsEnabled = choosePersons.IsEnabled = model.CanEditRequisites;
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
            accept.Content = model.State is DocView.Presentation.Core.DocumentSaveDialogState.Completed or DocView.Presentation.Core.DocumentSaveDialogState.Captured ? "Закрыть" : "ОК";
            accept.IsEnabled = model.State is DocView.Presentation.Core.DocumentSaveDialogState.Completed or DocView.Presentation.Core.DocumentSaveDialogState.Captured ||
                (ready ? model.SaveCommand.CanExecute(null) && (original.IsChecked != true || model.OriginalStorageId is not null) : model.ReviewRequisitesCommand.CanExecute(null));
            if (ready && original.IsChecked == true && model.OriginalStorageId is null) status.Text = "Выберите хранилище оригинала.";
        }
        finally { changing = false; }
        if (model.State == DocView.Presentation.Core.DocumentSaveDialogState.Completed &&
            model.Result is { FollowUpIssues.IsEmpty: true } && IsVisible && !closing) Close();
    }
}
