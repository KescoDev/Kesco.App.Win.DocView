using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private WorkBatchService? documentMenuWorkService61;
    private System.Windows.Threading.DispatcherOperation? documentAvailability61;

    // WPF reports the old HWND's deactivation before the new owned HWND becomes active. Observe the
    // settled focus once, so moving between independent viewers/dialogs does not resume the DB queue.
    private void UpdateDocumentNotificationAvailability61()
    {
        void Apply() => notifications.SetAvailability(!closing && archiveLoaded && (RootCanReconcile || ActiveDocumentChild ||
            applyingOverlays && OverlayViews().Any(view => view.Surface.OverlayGuardInProgress)),
            !ActiveDocumentChild && (workspace.IsBusy || workspace.IsCardBusy));
        if (closing || documentWindows.Count == 0)
        {
            documentAvailability61?.Abort(); documentAvailability61 = null; Apply(); return;
        }
        if (documentAvailability61 is not null) return;
        documentAvailability61 = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        { documentAvailability61 = null; Apply(); });
    }

    /// <summary>Только подключение: повторно использует существующие фабрики с зафиксированными полномочиями независимого окна.</summary>
    private void ConfigureDocumentMenu61(DocumentWindow window)
    {
        var key = window.SessionKey; int? actor = shell.OwnEmployeeId;
        var people = new DocumentPeopleMenuLifetime61();
        var found = key.Context is FoundDocumentContext foundContext && foundContext.EmployeeId == actor && callbackSearch is not null
            ? searchFactory?.Invoke() : null;
        var work = documentMenuWorkService61 is { } service ? new DocumentMenuWorkAdmission60(service) : null;
        var typed = typedForms60 is { } forms ? new TypedFormMenuAdmission60(forms, action => window.Dispatcher.InvokeAsync(() => { action(); window.NotifyMenu61(); }).Task) : null;
        work?.Select(actor, [key.DocumentId]); typed?.Select(key.Context, key.DocumentId);
        if (work is not null) work.Changed += (_, _) => window.Dispatcher.BeginInvoke(window.NotifyMenu61);
        var ports = new DocumentWindowMenuPorts61
        {
            HttpLink = () => CaptureDocumentHttpLink60(key.DocumentId),
            InWork = () => work?.Membership(key.DocumentId),
            CanAddForm = typed is null ? null : () => typed.Snapshot?.CanAddForm == true,
            PersonFolder = current =>
            {
                if (workspace.Catalog.Preferences?.Order.Contains('L') != true) return null;
                var row = new ArchiveDocumentRow(key.DocumentId, "", "", "", null, "", false, "", null, "", null);
                return CreatePersonFolderMenu(key.Context, row, current, people);
            },
            TypedChildren = capture => BuildDocumentTypedMenu61(window, capture, typed?.Snapshot),
            Refresh = () => { work?.Invalidate(); typed?.Select(null, null); typed?.Select(key.Context, key.DocumentId); },
            Dispose = async () =>
            {
                try { if (work is not null) await work.DisposeAsync(); }
                finally
                {
                    try { if (typed is not null) await typed.DisposeAsync(); }
                    finally { try { await people.DisposeAsync(); } finally { if (found is not null) await found.DisposeAsync(); } }
                }
            }
        };
        void Set(string id, Func<DocumentWindowAction61, Task> action) => ports.Actions[id] = action;
        if (nativeSave is not null)
            Set("Menu.NativeRendition", capture => nativeSave.ShowNewAsync(capture.Owner, capture.Context, capture.Token, capture.DocumentId));
        if (featureEntries?.ScannerAdd is { } scanner)
            Set("Menu.ScannerAdd", capture => capture.ShowAsync(token => scanner(capture.Owner, capture.Context, capture.DocumentId, token)));
        if (featureEntries?.NativePrint is not null || featureEntries?.NativeElectronicFormPrint is not null)
        {
            ports.Capabilities["Menu.Print"] = (image, variant) => variant?.Kind == ContentVariantKind.ElectronicData
                ? featureEntries.NativeElectronicFormPrint is not null : image is not null && featureEntries.NativePrint is not null;
            Set("Menu.Print", capture => capture.ShowAsync(token => DocumentFeatureRoutes61.PrintAsync(featureEntries, capture.Owner,
                capture.Context, capture.DocumentId, capture.Image, capture.Variant, token)));
        }
        if (featureEntries?.NativeMailSelection is not null || featureEntries?.NativeMail is not null)
        {
            ports.Capabilities["Menu.Email"] = (image, _) => featureEntries.NativeMailSelection is not null || image is not null && featureEntries.NativeMail is not null;
            Set("Menu.Email", capture => capture.ShowAsync(token => DocumentFeatureRoutes61.MailAsync(featureEntries, capture.Owner,
                capture.Context, [capture.DocumentId], capture.Image, token)));
        }
        if (archiveOutputFactory is { } output && actor is > 0)
            Set("Menu.ArchiveImageOutput", capture => capture.ShowAsync(token =>
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult<Window>(output(capture.Owner, capture.Context, [capture.DocumentId], capture.Image?.ImageId, actor.Value));
            }));
        if (NativeArchiveMutationFactory is { } delete)
            Set("Menu.NativeDocumentDelete", capture => capture.ShowAsync(token => delete(capture.Owner,
                DocumentArchiveReviewKind.DocumentDelete, capture.Context, capture.DocumentId, null, token)));
        if (found is { SupportsRemoval: true } && callbackSearch is { } foundReader)
        {
            ports.Capabilities["Menu.RemoveFound"] = (_, _) => found.CanSearch;
            Set("Menu.RemoveFound", async capture =>
            {
                using var cancellation = capture.Token.Register(found.Cancel);
                await found.RemoveFromFoundAsync((FoundDocumentContext)capture.Context, capture.DocumentId, foundReader);
                if (capture.IsCurrent()) PublishDocumentMutation(capture.DocumentId);
            });
        }
        if (workBatchFactory is { } batch && actor is > 0)
        {
            foreach (string id in new[] { "Archive.AddToWork", "Archive.WorkPlaces", "Archive.EndWork" })
                Set(id, async capture =>
                {
                    await capture.ShowAsync(token =>
                    {
                        token.ThrowIfCancellationRequested();
                        var operation = batch(new(actor.Value, null), [capture.DocumentId], id == "Archive.EndWork");
                        return Task.FromResult<Window>(new WorkBatchWindow(operation, logger, messagePreferences?.Current?.ReadOnEndWork ?? 2) { Owner = capture.Owner });
                    });
                    if (capture.IsCurrent()) { work?.Invalidate(); PublishDocumentMutation(capture.DocumentId); }
                });
        }
        if (linkEditorFactory is not null)
            Set("Menu.LinkDocument", async capture =>
            {
                DocumentLinksWindow? dialog = null;
                await capture.ShowAsync(token =>
                {
                    token.ThrowIfCancellationRequested();
                    dialog = new DocumentLinksWindow(workspace.Catalog.CreateLinkPopup(capture.Context, capture.DocumentId), window,
                        id => OpenDocumentAsync(new DocumentNodeContext(capture.DocumentId), id),
                        owner => linkEditorFactory(new(capture.Context, capture.DocumentId), owner), PublishDocumentMutation, startCreate: true,
                        httpLink: id => CaptureDocumentHttpLink60(id), existingWindows: CaptureExistingDocumentTargets60) { Owner = window };
                    return Task.FromResult<Window>(dialog);
                });
                if (capture.IsCurrent() && dialog?.ShowInCatalogRequested == true) await workspace.PinAndSelectAsync(capture.DocumentId);
            });
        Set("Document.CopyId", capture => { Clipboard.SetText(capture.DocumentId.ToString(CultureInfo.InvariantCulture)); return Task.CompletedTask; });
        Set("Document.CopyName", capture => { Clipboard.SetText(DocumentCaptionFormatter.Standard(new(capture.DocumentId, capture.Details.Title,
            capture.Details.TypeName, capture.Details.Number, capture.Details.DocumentDate, capture.Details.Description))); return Task.CompletedTask; });
        Set("Document.CopyLink", capture =>
        {
            if (ports.HttpLink() is { } address)
            {
                string caption = DocumentCaptionFormatter.Standard(new(capture.DocumentId, capture.Details.Title,
                    capture.Details.TypeName, capture.Details.Number, capture.Details.DocumentDate, capture.Details.Description));
                var data = new DataObject(); data.SetText(address); data.SetData(DataFormats.Html, DocumentClipboard60.HtmlLink(address, caption));
                Clipboard.SetDataObject(data, true);
            }
            return Task.CompletedTask;
        });
        window.ConfigureMenu61(ports);
    }

    private MenuItem? BuildDocumentTypedMenu61(DocumentWindow window, DocumentWindowAction61 capture, TypedElectronicFormMenu60? snapshot)
    {
        if (typedForms60 is not { } service) return null;
        var menu = new MenuItem { Header = "Создать вытекающий документ...", IsEnabled = snapshot?.Children.Count > 0 };
        AutomationProperties.SetAutomationId(menu, "Menu.ChildForm");
        if (snapshot?.DocumentId != capture.DocumentId) { menu.IsEnabled = false; return menu; }
        int? person = workspace.Catalog.Preferences?.CurrentOrganizationId;
        foreach (var target in snapshot.Children)
        {
            var item = new MenuItem { Header = target.Caption };
            item.Command = new DocumentMenuCommand61(() => capture.IsCurrent(), () => window.RunCapturedMenu61(capture, async () =>
            {
                var plan = await service.PrepareAsync(capture.Context, snapshot, target, person, false, capture.Token);
                if (!capture.IsCurrent()) return;
                if (plan.ConfirmationRequired)
                {
                    if (MessageBox.Show(window, "Вытекающий документ этого типа уже существует. Создать ещё один?", "Создание документа",
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes || !capture.IsCurrent()) return;
                    plan = await service.PrepareAsync(capture.Context, snapshot, target, person, true, capture.Token);
                }
                if (!capture.IsCurrent() || plan.Address is null) return;
                await capture.ShowAsync(token => Task.FromResult<Window>(new TypedElectronicFormWindow60(plan.Address, target.Caption, logger) { Owner = window }));
            }));
            menu.Items.Add(item);
        }
        return menu;
    }
}

/// <summary>Одинаковая маршрутизация зафиксированных фабрик печати и почты для оболочки и независимых окон документов.</summary>
internal static class DocumentFeatureRoutes61
{
    internal static Task<Window> PrintAsync(FeatureEntryPoints features, Window owner, DocumentReadContext context, int id,
        DocumentImageMetadata? image, DocumentContentKey? variant, CancellationToken token)
    {
        if (variant?.Kind == ContentVariantKind.ElectronicData)
            return features.NativeElectronicFormPrint?.Invoke(owner, context, id, token) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        if (image is not null && features.NativePrint is { } print) return print(owner, context, image, token);
        return features.Print is { } fallback ? Task.FromResult(fallback(owner)) : throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
    }
    internal static Task<Window> MailAsync(FeatureEntryPoints features, Window owner, DocumentReadContext context, int[] ids,
        DocumentImageMetadata? image, CancellationToken token)
    {
        if (features.NativeMailSelection is { } selected) return selected(owner, context, ids, image, token);
        if (image is not null && features.NativeMail is { } mail) return mail(owner, context, image, null, token);
        return features.Mail is { } fallback ? Task.FromResult(fallback(owner)) : throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
    }
}
