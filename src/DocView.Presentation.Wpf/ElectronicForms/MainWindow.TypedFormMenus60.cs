using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private TypedElectronicFormService60? typedForms60;
    private TypedFormMenuAdmission60? typedFormAdmission60;
    internal void ConfigureTypedFormMenus60(TypedElectronicFormService60 service)
    {
        typedForms60 = service;
        typedFormAdmission60 = new(service, action => Dispatcher.InvokeAsync(action).Task);
        typedFormAdmission60.Failed += error => logger.LogWarning(error, "Typed form menu admission failed");
        void Select() => typedFormAdmission60.Select(workspace.ReadContext,
            documents.SelectedItems.Count == 1 && documents.SelectedItem is ArchiveDocumentRow row ? row.DocumentId : null);
        documents.SelectionChanged += (_, _) => Select();
        workspace.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(workspace.ReadContext)) Select(); };
        Select();
    }

    internal async Task DisposeTypedFormMenus60Async()
    { if (typedFormAdmission60 is { } admission) await admission.DisposeAsync(); }

    private void AddTypedFormMenuBindings60(Dictionary<string, MenuItem> bindings, ArchiveDocumentRow[] rows, Func<bool> current)
    {
        if (rows.Length != 1) return;
        var snapshot = typedFormAdmission60?.Snapshot;
        if (snapshot?.DocumentId != rows[0].DocumentId) snapshot = null;
        if (bindings.TryGetValue("AddForm", out var add)) add.IsEnabled &= snapshot?.CanAddForm == true;
        var children = new MenuItem { Header = "Создать вытекающий документ…", IsEnabled = snapshot?.Children.Count > 0 };
        bindings["ChildForm"] = children;
        var origin = workspace.ReadContext;
        if (snapshot is null || origin is null || typedForms60 is null) return;
        int? person = workspace.Catalog.Preferences?.CurrentOrganizationId;
        MenuItem Make(TypedElectronicFormTarget60 target, string caption)
        {
            var item = new MenuItem { Header = caption };
            item.Click += async (_, _) => await RunAsync(async () =>
            {
                if (!current() || closing) return;
                var plan = await typedForms60.PrepareAsync(origin, snapshot, target, person, false, startupLifetime.Token);
                if (!current()) return;
                if (plan.ConfirmationRequired)
                {
                    if (MessageBox.Show(this, "Вытекающий документ этого типа уже существует. Создать ещё один?", "Создание документа",
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes || !current()) return;
                    plan = await typedForms60.PrepareAsync(origin, snapshot, target, person, true, startupLifetime.Token);
                }
                if (!current() || plan.Address is null) return;
                await OpenCapturedFeatureAsync($"TypedForm60:{snapshot.DocumentId}:{target.TypeId}:{target.FieldId}", token =>
                {
                    token.ThrowIfCancellationRequested();
                    if (!current()) throw new OperationCanceledException(token);
                    return Task.FromResult<Window>(new TypedElectronicFormWindow60(plan.Address, caption, logger) { Owner = this });
                });
            });
            return item;
        }
        foreach (var target in snapshot.Children) children.Items.Add(Make(target, target.Caption));
        if (snapshot.Answer is { } answer) bindings["AnswerForm"] = Make(answer, "Создать ответ…");
    }
}
