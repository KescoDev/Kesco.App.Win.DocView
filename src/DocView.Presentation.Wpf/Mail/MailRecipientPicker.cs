using System.Collections.Immutable;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Explicit confirmation of one original directory contact; manual mail input remains independent.</summary>
internal static class MailRecipientPicker
{
    internal static async Task<MailRecipient?> ChooseAsync(Window owner, IMailRecipientDirectory directory, int actor,
        Func<Window, string, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> choosePersons, CancellationToken token)
    {
        var people = await choosePersons(owner, "", token); if (people is not { Count: > 0 }) return null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        var contacts = ImmutableArray.CreateBuilder<MailRecipient>();
        foreach (var person in people) contacts.AddRange(await directory.ReadAsync(actor, person.Id, deadline.Token));
        var choices = contacts.DistinctBy(x => (x.Address, x.PersonId, x.SubordinatePersonId)).ToArray();
        var window = new Window { Owner = owner, Title = "Выбор получателя", Width = 650, Height = 380, MinWidth = 450, MinHeight = 260,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        LegacyParityVisuals.Dialog(window);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var root = new DockPanel { Margin = new Thickness(8) }; window.Content = root;
        var rows = new ListBox { ItemsSource = choices.Select(x => new Choice(x, $"{x.Name} <{x.Address}>")).ToArray(), DisplayMemberPath = nameof(Choice.Caption) };
        MailRecipient? selected = null;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var confirm = FeatureUi.Button("Выбрать", "Mail.Recipient.Confirm", () =>
        { if (rows.SelectedItem is Choice choice) { selected = choice.Contact; window.Close(); } return Task.CompletedTask; });
        buttons.Children.Add(confirm); buttons.Children.Add(FeatureUi.Button("Отмена", "Mail.Recipient.Cancel", () => { window.Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons); root.Children.Add(rows);
        window.Closed += (_, _) => closed.TrySetResult();
        using var cancel = token.Register(() => window.Dispatcher.BeginInvoke(new Action(window.Close)));
        window.Show(); await closed.Task; token.ThrowIfCancellationRequested(); owner.Activate(); return selected;
    }
    private sealed record Choice(MailRecipient Contact, string Caption);
}
