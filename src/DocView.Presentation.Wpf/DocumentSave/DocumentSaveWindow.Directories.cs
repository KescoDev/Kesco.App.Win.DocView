using System.Windows;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentSaveWindow
{
    private async Task InitializeAsync()
    {
        await model.LoadDefaultsCommand.ExecuteAsync();
        if (directories is null || closing) return;
        try
        {
            var capturedType = model.Input.Values.TypeId; var capturedPersons = model.Input.EditablePersonIds;
            var rows = await directories.ResolveSelectedAsync(capturedType, capturedPersons, directoryLifetime.Token);
            if (closing || model.Input.Values.TypeId != capturedType || !model.Input.EditablePersonIds.SequenceEqual(capturedPersons)) return;
            changing = true;
            try { type.ItemsSource = rows.Types; people.ItemsSource = rows.Persons; }
            finally { changing = false; }
            Render();
        }
        catch (OperationCanceledException) when (directoryLifetime.IsCancellationRequested) { }
        catch (Exception failure)
        {
            logger.LogWarning(new EventId(2455, "SaveSelectedNamesFailure"), failure,
                "Selected save captions unavailable with {ExceptionType}", failure.GetType().Name);
            // Отображаемые идентификаторы сохраняются; отсутствие подписей не обходит достоверные проверки Save.
            Render();
        }
    }

    private void WireDirectories()
    {
        foreach (var button in new[] { chooseType, choosePersons, chooseStorage })
            button.Visibility = directoryPicker is null ? Visibility.Collapsed : Visibility.Visible;
        Id(chooseType, "ChooseType"); Id(choosePersons, "ChoosePersons"); Id(chooseStorage, "ChooseStorage");
        chooseType.Click += async (_, _) =>
        {
            if (closing || !model.CanEditRequisites || directoryPicker is null) return;
            var selected = await directoryPicker.TypeAsync();
            if (selected is null || closing || !model.CanEditRequisites) return;
            changing = true;
            try { type.ItemsSource = new[] { selected }; }
            finally { changing = false; }
            model.UpdateInput(model.Input with { Values = model.Input.Values with { TypeId = selected.Id } });
            await model.RefreshTypeCommand.ExecuteAsync();
        };
        choosePersons.Click += async (_, _) =>
        {
            if (closing || !model.CanEditRequisites || directoryPicker is null) return;
            var selected = await directoryPicker.PersonsAsync(model.Input.EditablePersonIds);
            if (selected is null || closing || !model.CanEditRequisites) return;
            changing = true;
            try { people.ItemsSource = selected; }
            finally { changing = false; }
            model.UpdateInput(model.Input with { EditablePersonIds = [.. selected.Select(row => row.Id)] });
        };
        chooseStorage.Click += async (_, _) =>
        {
            if (closing || !model.CanEdit || directoryPicker is null) return;
            var selected = await directoryPicker.StorageAsync(model.OriginalStorageId);
            if (selected is null || closing || !model.CanEdit) return;
            changing = true;
            try { storage.ItemsSource = new[] { selected }; original.IsChecked = true; }
            finally { changing = false; }
            model.ChooseOriginalStorage(selected.Id); Render();
        };
    }

    /// <summary>Обновляет только выбранные строки; результаты справочников запрашиваются только при явной навигации выбора.</summary>
    private void PreserveSelectedRows()
    {
        if (directories is null) return;
        var typeId = model.Input.Values.TypeId;
        if (typeId > 0 && !type.Items.Cast<LookupEntry>().Any(row => row.Id == typeId))
            type.ItemsSource = new[] { PagedSaveDirectoryViewModel.Unresolved(typeId) };
        var persons = people.Items.Cast<LookupEntry>().ToDictionary(row => row.Id);
        if (!model.Input.EditablePersonIds.SequenceEqual(people.Items.Cast<LookupEntry>().Select(row => row.Id)))
            people.ItemsSource = model.Input.EditablePersonIds.Select(id => persons.GetValueOrDefault(id) ?? PagedSaveDirectoryViewModel.Unresolved(id)).ToArray();
        if (model.OriginalStorageId is { } storageId && !storage.Items.Cast<LookupEntry>().Any(row => row.Id == storageId))
            storage.ItemsSource = new[] { PagedSaveDirectoryViewModel.Unresolved(storageId) };
    }

    private static FrameworkElement DirectoryField(FrameworkElement field, Button choose)
    {
        var panel = new DockPanel(); DockPanel.SetDock(choose, Dock.Right); panel.Children.Add(choose); panel.Children.Add(field); return panel;
    }
}
