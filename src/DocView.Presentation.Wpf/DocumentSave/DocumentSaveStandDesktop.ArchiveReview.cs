using System.Collections.Immutable;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentSaveStandDesktop
{
    private DocumentArchiveReviewWindow? archiveReviewWindow;
    /// <inheritdoc />
    public bool CanReviewArchiveMutations => IsAvailable;
    /// <inheritdoc />
    public async Task<DocumentArchiveReviewOutcome> ReviewArchiveMutationAsync(DocumentArchiveReviewKind kind, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess();
        if (!IsAvailable || archiveReviewWindow is not null || targetWindow is not null) throw new InvalidOperationException("Archive review unavailable.");
        var first = (await CurrentTargetAsync(token)).Facts;
        DocumentMergeFacts? second = null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(5));
        if (kind == DocumentArchiveReviewKind.Merge)
        {
            var selection = new DocumentSaveTargetViewModel(runtime!.Boundary, runtime.Context, logging.CreateLogger<DocumentSaveTargetViewModel>());
            var chooser = new DocumentSaveTargetWindow(selection, logging) { Owner = owner, Title = "Выберите второй документ" }; targetWindow = chooser;
            try
            {
                await OwnedWindowRequest.ObserveAsync(chooser, chooser.ShowAsync(), deadline.Token);
                if (chooser.Selection is not { } choice) return DocumentArchiveReviewOutcome.Cancelled;
                second = choice.Facts;
            }
            finally { await chooser.CloseOwnedAsync(); targetWindow = null; }
            if (first.Properties.DocumentId == second.Properties.DocumentId) return DocumentArchiveReviewOutcome.Conflict;
        }
        var interaction = new ArchiveReviewInteraction();
        var model = new DocumentArchiveReviewViewModel(kind, first, second, runtime!.Boundary, interaction, logging);
        var window = new DocumentArchiveReviewWindow(model, logging) { Owner = owner }; archiveReviewWindow = window; interaction.Owner = window;
        try
        {
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), deadline.Token);
            return model.Outcome ?? DocumentArchiveReviewOutcome.Cancelled;
        }
        finally { await window.CloseOwnedAsync(); archiveReviewWindow = null; }
    }

    /// <summary>Явные ограниченные исходные предупреждения и запросы удаления без отправки серверных действий.</summary>
    private sealed class ArchiveReviewInteraction : IDocumentArchiveReviewInteraction
    {
        internal Window Owner { get; set; } = null!;
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentMergeWarning> warnings, CancellationToken token) => AskAsync(
            "Проверка объединения", string.Join("\n", warnings.Select(w => w == DocumentMergeWarning.BothElectronicForms
                ? "В обоих документах есть электронная форма." : "Электронная форма удаляемого документа имеет другой тип.")) + "\nПодтвердить этот выбор?", token);
        public Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts target, CancellationToken token) => AskAsync(
            kind == DocumentArchiveReviewKind.DocumentDelete ? "Удаление документа" : "Удаление электронной формы",
            $"Документ {target.Properties.DocumentId}.\n" + (kind == DocumentArchiveReviewKind.DocumentDelete
                ? "Подтвердить удаление именно этого документа?" : "Подтвердить удаление электронной формы именно этого документа?") +
            "\nДоступность действия будет проверена отдельно.", token);
        private async Task<bool> AskAsync(string title, string text, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); var prompt = new ArchiveConfirmationWindow(title, text) { Owner = Owner };
            try { await OwnedWindowRequest.ObserveAsync(prompt, prompt.ShowAsync(), token); return prompt.Accepted; }
            finally { await prompt.CloseOwnedAsync(); }
        }
    }

    /// <summary>Запрос «Да/Нет» с фактическим сроком жизни, наблюдаемым переносимым запросом проверки.</summary>
    internal sealed class ArchiveConfirmationWindow : Window, IOwnedLookupWindow
    {
        private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Accepted { get; private set; }
        internal ArchiveConfirmationWindow(string title, string text)
        {
            Title = title; Width = 470; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; Background = InterfaceBrushes.Control;
            AutomationProperties.SetAutomationId(this, "Save.ArchiveReview.Prompt");
            var root = new StackPanel { Margin = new Thickness(16) }; Content = root;
            root.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; root.Children.Add(actions);
            foreach (bool yes in new[] { true, false })
            {
                var button = new Button { Content = yes ? "Да" : "Нет", IsDefault = !yes, MinWidth = 85, Margin = new Thickness(4), Padding = new Thickness(8, 4, 8, 4) };
                AutomationProperties.SetAutomationId(button, "Save.ArchiveReview.Prompt." + (yes ? "Accept" : "Cancel"));
                button.Click += (_, _) => { Accepted = yes; Close(); }; actions.Children.Add(button);
            }
            PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
            Closed += (_, _) => closed.TrySetResult();
        }
        internal Task ShowAsync() { Show(); return closed.Task; }
        public async Task CloseOwnedAsync() { if (!closed.Task.IsCompleted) Close(); await closed.Task; }
    }
}
