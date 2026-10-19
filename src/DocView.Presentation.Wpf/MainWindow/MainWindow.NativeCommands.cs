using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly HashSet<Window> nativeCommandWindows = [];
    private bool nativeEntryPending;
    private Task nativeCopyOperation = Task.CompletedTask;
    private bool NativeCommandIsOpen => nativeEntryPending || nativeCommandWindows.Count != 0;
    private Func<Window, DocumentReadContext, DocumentImageMetadata, CancellationToken, Task<Window>>? NativeImageDeleteFactory =>
        featureEntries?.NativeImageDelete ?? (nativeSave is null ? null : nativeSave.CreateImageDeletionWindowAsync);
    private Func<Window, DocumentArchiveReviewKind, DocumentReadContext, int, int?, CancellationToken, Task<Window>>? NativeArchiveMutationFactory =>
        featureEntries?.NativeArchiveMutation ?? (nativeSave is null ? null : nativeSave.CreateArchiveMutationWindowAsync);
    private Func<Window, DocumentReadContext, int, DocumentEditorViewModel, bool, CancellationToken, Task>? NativeCopyFactory =>
        featureEntries?.NativeCopySelection ?? (featureEntries?.NativeCopy is { } legacyCopy
            ? (owner, origin, id, editor, selected, token) => selected ? throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable) : legacyCopy(owner, origin, id, editor, token)
            : nativeSave is null ? null : (owner, origin, id, editor, selected, token) => nativeSave.ShowCopyAsync(owner, origin, id, editor, token, selected));
    private DocumentEditorViewModel? NativeCopyEditor => featureEntries?.NativeCopySource?.Invoke() ?? contentSurface?.InlineEditor?.Editor;
    private bool NativeCopyReady => NativeCopyEditor is { CanEdit: true, ArchiveKey: { } key } &&
        key.Origin == model.Preview?.ContentContext && key.Image == model.Preview.SelectedImage;
    private static string NativeCommandCaption(string id) => id switch
    {
        "Menu.NativeCopy" => "Копировать в новое изображение…",
        "Menu.NativeImageDelete" => "Удалить текущее изображение…",
        "Menu.NativeDocumentDelete" => "Удалить документ…",
        "Menu.NativeElectronicDelete" => "Удалить электронную форму…",
        "Menu.NativeMerge" => "Объединить два выделенных документа…",
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    /// <summary>Одно зафиксированное реальное создание и представление владеют допуском команд до фактического завершения и Closed.</summary>
    private async Task OpenNativeCommandWindowAsync(string key, int[] capturedDocuments, Func<CancellationToken, Task<Window>> factory)
    {
        if (closing || nativeSaveBusy || NativeCommandIsOpen) return;
        nativeEntryPending = true; UpdateState();
        try
        {
            await OpenCapturedFeatureAsync(key, async token =>
            {
                var window = await factory(token);
                nativeCommandWindows.Add(window);
                window.Closed += (_, _) =>
                {
                    nativeCommandWindows.Remove(window);
                    if (!closing)
                    {
                        bool changed = window.DataContext switch
                        {
                            DocumentArchiveReviewViewModel { NativeResult: { Outcome: NativeArchiveMutationOutcome.ServerConfirmed or NativeArchiveMutationOutcome.Unknown } } => true,
                            DocumentImageDeletionViewModel { Result: { Outcome: DocumentImageDeletionOutcome.Completed or DocumentImageDeletionOutcome.OutcomeUnknown } } => true,
                            _ => false
                        };
                        if (changed) foreach (int id in capturedDocuments.Distinct()) PublishDocumentMutation(id);
                        var observation = window.DataContext switch
                        {
                            DocumentArchiveReviewViewModel { NativeResult: { } result } => (result.OperationId, result.Outcome == NativeArchiveMutationOutcome.Unknown),
                            DocumentImageDeletionViewModel { Result: { } result } => (result.OperationId, result.Outcome == DocumentImageDeletionOutcome.OutcomeUnknown),
                            _ => (Guid.Empty, false)
                        };
                        if (changed && observation.Item1 != Guid.Empty)
                        {
                            string caption = observation.Item2 ? "Результат архивной операции не подтверждён. Повторная запись не выполняется. Идентификатор операции:" :
                                "Архивная операция подтверждена. Идентификатор операции:";
                            nativeSaveFeedback.Inlines.Clear();
                            var heading = new System.Windows.Documents.Run();
                            DesktopLanguagePresentation.SetStatic(heading, System.Windows.Documents.Run.TextProperty, caption);
                            nativeSaveFeedback.Inlines.Add(heading); nativeSaveFeedback.Inlines.Add(new System.Windows.Documents.LineBreak());
                            nativeSaveFeedback.Inlines.Add(new System.Windows.Documents.Run(observation.Item1.ToString("D")));
                            nativeSaveFeedback.Visibility = Visibility.Visible;
                        }
                        UpdateState();
                    }
                };
                return window;
            });
        }
        finally { nativeEntryPending = false; if (!closing) UpdateState(); }
    }

    /// <summary>Удерживает собственный источник и запрещает ввод через исходный интерфейс нового представления, а не Replace.</summary>
    private async Task OpenNativeCopyAsync()
    {
        if (!shell.CanExecute("Menu.NativeCopy") || NativeCopyFactory is not { } factory ||
            workspace.ReadContext is not { } origin || workspace.Details is not { } target ||
            NativeCopyEditor is not { } editor || editor.ArchiveKey is not { } sourceKey) return;
        long revision = editor.State!.Graph.Revision;
        var selectedPages = editor.SelectedPages.ToHashSet();
        var frozen = new Dictionary<Window, bool>();
        nativeSaveBusy = true; UpdateState();
        try
        {
            // Другие собственные представления могут разделять этот черновик. Блокируем их ввод вместе с основным редактором до любого ожидания.
            foreach (Window window in System.Windows.Application.Current.Windows)
            {
                if (window == this || !window.IsVisible) continue;
                for (Window? parent = window.Owner; parent is not null; parent = parent.Owner)
                    if (parent == this) { frozen.Add(window, window.IsEnabled); window.IsEnabled = false; break; }
            }
            var destinations = workspace.Documents.ToArray();
            var prompt = new NativeCopyPrompt(destinations, target.DocumentId, sourceKey, revision,
                (nativeSave is not null || featureEntries?.NativeCopySelection is not null) && editor.Pages.Any(page => page.IsIncluded && editor.SelectedPages.Contains(page.Id))) { Owner = this };
            workWindow = prompt; UpdateState();
            try { if (prompt.ShowDialog() != true || closing) return; }
            finally { if (ReferenceEquals(workWindow, prompt)) workWindow = null; }
            // Интерфейс и навигация остаются заблокированными, пока порт внешнего кода не зафиксирует и не использует именно этот редактор.
            if (!ReferenceEquals(NativeCopyEditor, editor) || !editor.CanEdit || editor.State?.Graph.Revision != revision ||
                !selectedPages.SetEquals(editor.SelectedPages))
                throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            nativeCopyOperation = factory(this, origin, prompt.DocumentId, editor, prompt.SelectedOnly, startupLifetime.Token);
            await nativeCopyOperation;
        }
        finally
        {
            foreach (var entry in frozen) if (entry.Key.IsVisible) entry.Key.IsEnabled = entry.Value;
            nativeSaveBusy = false; if (!closing) UpdateState();
        }
    }

    private sealed class NativeCopyPrompt : Window
    {
        internal int DocumentId { get; private set; }
        internal bool SelectedOnly { get; private set; }
        internal NativeCopyPrompt(ArchiveDocumentRow[] destinations, int currentId, DocumentEditingOwnerKey source, long revision, bool canSelectPages)
        {
            Title = "Копировать в новое изображение…"; Width = 560; Height = 285; ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
            AutomationProperties.SetAutomationId(this, "NativeCopy.Window"); DesktopLanguagePresentation.Mark(this, TitleProperty);
            var root = new StackPanel { Margin = new Thickness(16) }; Content = root;
            var sourceLabel = new TextBlock { Text = "Источник: документ / изображение / версия черновика" };
            DesktopLanguagePresentation.Mark(sourceLabel, TextBlock.TextProperty); root.Children.Add(sourceLabel);
            root.Children.Add(new TextBlock { Text = $"#{source.Image.DocumentId} / #{source.Image.ImageId} / {revision}", Margin = new Thickness(0, 4, 0, 8) });
            var label = new TextBlock { Text = "Документ назначения из текущего списка:" };
            DesktopLanguagePresentation.Mark(label, TextBlock.TextProperty); root.Children.Add(label);
            var target = new ComboBox { ItemsSource = destinations,
                SelectedItem = destinations.FirstOrDefault(row => row.DocumentId == currentId), Margin = new Thickness(0, 8, 0, 8), MinHeight = 28 };
            var targetCaption = new FrameworkElementFactory(typeof(TextBlock));
            var targetBinding = new MultiBinding { StringFormat = "#{0} · {1}" };
            targetBinding.Bindings.Add(new Binding(nameof(ArchiveDocumentRow.DocumentId))); targetBinding.Bindings.Add(new Binding(nameof(ArchiveDocumentRow.Title)));
            targetCaption.SetBinding(TextBlock.TextProperty, targetBinding); target.ItemTemplate = new DataTemplate { VisualTree = targetCaption };
            AutomationProperties.SetAutomationId(target, "NativeCopy.Destination"); root.Children.Add(target);
            var pages = new CheckBox { Content = "Только выделенные страницы", IsEnabled = canSelectPages, Margin = new Thickness(0, 0, 0, 12) };
            DesktopLanguagePresentation.Mark(pages, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(pages, "NativeCopy.SelectedPages"); root.Children.Add(pages);
            var actions = new WrapPanel(); root.Children.Add(actions);
            var next = new Button { Content = "Продолжить…", IsDefault = true, MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Отмена", IsCancel = true, MinWidth = 100 };
            DesktopLanguagePresentation.Mark(next, ContentControl.ContentProperty); DesktopLanguagePresentation.Mark(cancel, ContentControl.ContentProperty);
            AutomationProperties.SetAutomationId(next, "NativeCopy.Continue"); AutomationProperties.SetAutomationId(cancel, "NativeCopy.Cancel");
            actions.Children.Add(next); actions.Children.Add(cancel);
            cancel.Click += (_, _) => Close();
            next.Click += (_, _) => { if (target.SelectedItem is not ArchiveDocumentRow row) { target.Focus(); return; }
                DocumentId = row.DocumentId; SelectedOnly = canSelectPages && pages.IsChecked == true; DialogResult = true; };
            Loaded += (_, _) => target.Focus();
        }
    }
}
