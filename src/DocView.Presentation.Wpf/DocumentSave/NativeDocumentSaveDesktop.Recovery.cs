using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    private async Task<int> ReadActorAsync(CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        int current = (await authors.ReadCurrentAnnotationAuthorAsync(deadline.Token))?.EmployeeId ??
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (actorId != 0 && actorId != current) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        EnsureRuntime(current);
        await remainders!.RestoreAsync(deadline.Token);
        return current;
    }

    /// <summary>Opens original actor/backend journal records without archive discovery or automatic business writes.</summary>
    /// <remarks>Explicit recovery never submits content again. New protected captures permit original missing-group
    /// completion after fresh review. Historical records without that capture and uncertain open attempts stay gated.</remarks>
    internal Task<bool> ShowRecoveryAsync(Window owner, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(disposed || queueStopped, this);
        if (entry is { IsCompleted: false }) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var recovery = ShowRecoveryOwnedAsync(owner, entryCancellation.Token); entry = recovery; return recovery;
    }

    private async Task<bool> ShowRecoveryOwnedAsync(Window owner, CancellationToken token)
    {
        int current = await ReadActorAsync(token);
        foreach (var id in remainders!.PendingOperationIds)
        {
            var retainedFirst = await journal!.ReadAsync(id, token);
            if (retainedFirst is { Phase: DocumentSavePhase.Completed or DocumentSavePhase.Aborted })
            {
                var aborted = retainedFirst.Phase == DocumentSavePhase.Aborted ? await saves!.RecoverAsync(id, token) : null;
                await ShowRemainderAsync(owner, id, token, aborted);
            }
        }
        var pending = await journal!.ReadPendingAsync(256, token);
        var own = pending.Where(item => item.ActorId == current && item.Backend == DocumentSaveBackend.NativeArchive).ToArray();
        if (own.Length == 0) return false;
        if (own.Length > 32) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var chooser = new NativeSaveRecoveryPicker(own) { Owner = owner };
        await OwnedWindowRequest.ObserveAsync(chooser, chooser.ShowAsync(), token);
        if (chooser.Selected is not { } original) return true;
        var fresh = await journal.ReadAsync(original.OperationId, token);
        if (fresh is null || !DocumentSaveJournalRules.HasSameRecord(fresh, original) ||
            fresh.ActorId != current || fresh.Backend != DocumentSaveBackend.NativeArchive)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        DocumentSaveRecoveryWindow? window = null;
        var interaction = new DocumentSaveCompletionInteraction(owner.Dispatcher, () => window ?? throw new InvalidOperationException("Recovery view unavailable."));
        var model = new DocumentSaveCompletionViewModel(original.OperationId, saves!, interaction, logging.CreateLogger<DocumentSaveCompletionViewModel>());
        try
        {
            window = new(model, logging) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
        }
        finally { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
        return true;
    }
}

/// <summary>Bounded selection of original journal identities; captions never supply mutation or recovery authority.</summary>
internal sealed class NativeSaveRecoveryPicker : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal DocumentSaveJournalEntry? Selected { get; private set; }
    internal NativeSaveRecoveryPicker(IReadOnlyList<DocumentSaveJournalEntry> entries)
    {
        if (entries.Count is < 1 or > 32 || entries.Select(entry => entry.OperationId).Distinct().Count() != entries.Count)
            throw new ArgumentException("Invalid recovery inventory.");
        Title = "Незавершённые сохранения"; Width = 640; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Save.Native.RecoveryPicker");
        var panel = new StackPanel { Margin = new Thickness(12) }; Content = panel;
        var choices = new ComboBox
        {
            ItemsSource = entries.Select(entry => new Choice(entry, $"{entry.OperationId:D}: {entry.Mode}, {entry.Phase}")),
            DisplayMemberPath = nameof(Choice.Caption),
            SelectedIndex = 0,
            Margin = new Thickness(0, 0, 0, 12)
        };
        panel.Children.Add(choices);
        var accept = new Button { Content = "Открыть проверку", IsDefault = true };
        accept.Click += (_, _) => { Selected = (choices.SelectedItem as Choice)?.Entry; Close(); }; panel.Children.Add(accept);
        AutomationProperties.SetAutomationId(accept, "Save.Native.RecoveryPicker.Accept");
        var cancel = new Button { Content = "Отмена", Margin = new Thickness(0, 6, 0, 0) }; cancel.Click += (_, _) => Close(); panel.Children.Add(cancel);
        Closed += (_, _) => closed.TrySetResult();
    }
    internal Task ShowAsync() { Show(); return closed.Task; }
    public Task CloseOwnedAsync() { if (!closed.Task.IsCompleted) Close(); return closed.Task; }
    private sealed record Choice(DocumentSaveJournalEntry Entry, string Caption)
    { public override string ToString() => nameof(Choice); }
}
