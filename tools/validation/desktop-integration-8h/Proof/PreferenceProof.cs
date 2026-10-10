using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static class PreferenceProof
{
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    internal static async Task RunAsync(Window owner, List<string> checks)
    {
        var store = new Source(); await using var model = new MessageSettingsViewModel(store, NullLogger.Instance);
        await model.ReloadAsync(); var views = typeof(PrintWindow).Assembly;
        var bridge = (ISignaturePreferencesStore)Activator.CreateInstance(views.GetType("DocView.Presentation.Wpf.ConfirmedMessageSignaturePreferenceStore", true)!, Internal,
            null, [new Func<MessageSettingsViewModel?>(() => model), owner.Dispatcher], null)!;
        var preferences = new SignaturePreferencesService(bridge, NullLogger<SignaturePreferencesService>.Instance, requireConfirmedRead: true);
        Require(await preferences.ReadAsync(default) && store.Writes == 0, "ActualConfirmedSignatureSourceDefaultNoWrite");
        Require(store.Reads == 1, "ConfirmedSignerDefaultDoesNotAddSqlRead");
        var snapshot = new DocumentSignatureSnapshot(new(new DocumentNodeContext(1), 1, null),
            new(1, 1, new(10, "Controlled", "1", null, false, ""), null, 1, 1, new(2026, 10, 1), new(2026, 10, 1), [], [], false, true, 0, DocumentPropertyFields.All),
            "content-v1", "financial-v1", 0, [], [new(1, "Operator"), new(2, "Substitute")], 1);
        foreach (bool choice in new[] { false, true })
        {
            var chooser = new SignatureEmployeeChoiceViewModel(snapshot, DocumentSignatureKind.Final, await preferences.ReadAsync(default), preferences, NullLogger<SignatureEmployeeChoiceViewModel>.Instance);
            var window = (Window)Activator.CreateInstance(views.GetType("DocView.Presentation.Wpf.SignatureEmployeeChoiceWindow", true)!, Internal, null, [chooser], null)!;
            window.Owner = owner; window.Show();
            Require(window.Title == "Document signature", "ActualSignerChooserEnglishCaption_" + choice);
            Require(Find<Button>(window, "Signatures.Choose.Cancel").IsDefault, "ActualSignerChooserDefaultCancel_" + choice);
            Find<CheckBox>(window, "Signatures.Choose.Message").IsChecked = choice;
            var sign = Find<Button>(window, "Signatures.Choose.2.Sign"); await ((AsyncUiCommand)sign.Command).ExecuteAsync(sign.CommandParameter);
            await WaitAsync(() => !window.IsVisible);
            Require(chooser.Result is { EmployeeForId: 2 } intent && intent.SendMessage == choice && intent.Kind == DocumentSignatureKind.Final &&
                store.Current.MessageOnEndSign == choice && model.Current?.MessageOnEndSign == choice, "ActualSubstituteChooserExplicitPreferenceBeforeIntent_" + choice);
        }
        int written = store.Writes;
        var cancelled = new SignatureEmployeeChoiceViewModel(snapshot, DocumentSignatureKind.Final, true, preferences, NullLogger<SignatureEmployeeChoiceViewModel>.Instance);
        var cancelView = (Window)Activator.CreateInstance(views.GetType("DocView.Presentation.Wpf.SignatureEmployeeChoiceWindow", true)!, Internal, null, [cancelled], null)!;
        cancelView.Owner = owner; cancelView.Show(); Find<CheckBox>(cancelView, "Signatures.Choose.Message").IsChecked = false;
        Find<Button>(cancelView, "Signatures.Choose.Cancel").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await WaitAsync(() => !cancelView.IsVisible);
        Require(cancelled.Result is null && store.Writes == written, "ActualSignerCancelDoesNotPersistOrProduceIntent");

        Window Settings() => (Window)Activator.CreateInstance(views.GetType("DocView.Presentation.Wpf.MessageSettingsWindow", true)!, Internal, null, [model, true], null)!;
        var settings = Settings(); settings.Owner = owner; settings.Show();
        Find<CheckBox>(settings, "Settings.Messages.MessageOnEndSign").IsChecked = false;
        Find<Button>(settings, "Settings.Messages.Cancel").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await WaitAsync(() => !settings.IsVisible);
        Require(store.Writes == written && store.Current.MessageOnEndSign, "ActualMessageSettingsCancelPreservesSignaturePreference");
        await preferences.WriteAsync(false, default);
        settings = Settings(); settings.Owner = owner; settings.Show();
        Find<TextBox>(settings, "Settings.Messages.ReadTimeout").Text = "7001";
        await preferences.WriteAsync(true, default);
        Require(Find<CheckBox>(settings, "Settings.Messages.MessageOnEndSign").IsChecked == true, "UntouchedSettingsFlagReflectsConfirmedChooserChange");
        Find<Button>(settings, "Settings.Messages.Apply").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await WaitAsync(() => !settings.IsVisible);
        Require(store.Current.MessageOnEndSign && store.Current.ReadTimeout == 7001, "UntouchedSettingsDraftCannotOverwriteConfirmedChooserChange");

        store.Fail = true; await RequireRefusalAsync(() => preferences.WriteAsync(false, default));
        Require(model.RequiresReload && model.SqlDiagnosticPublished, "UnconfirmedSqlPreferenceHasBarrierAndCommonDiagnosticMarker");
        int afterFailure = store.Writes; await RequireRefusalAsync(() => preferences.WriteAsync(false, default));
        Require(store.Writes == afterFailure, "UnconfirmedPreferenceCannotRetryBeforeExplicitReread");
        int readsBefore = store.Reads; await RequireRefusalAsync(() => preferences.ReadAsync(default));
        Require(store.Reads == readsBefore, "OpeningSignerCannotAutomaticallyRereadUnknownPreference");
        store.Fail = false; await model.ReloadAsync(); await preferences.ReadAsync(default);
        store.Started = new(TaskCreationOptions.RunContinuationsAsynchronously); store.Block = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var cancellation = new CancellationTokenSource())
        {
            var writing = preferences.WriteAsync(false, cancellation.Token); await store.Started.Task; cancellation.Cancel();
            await RequireRefusalAsync(() => writing); Require(model.IsBusy, "CancelledChooserDoesNotAbandonOwnedSettingWrite");
            store.Block.TrySetResult(); await WaitAsync(() => !model.IsBusy);
            Require(model.Current?.MessageOnEndSign == false, "OwnedPreferenceWriteObservedAfterCallerCancellation");
        }
        store.Started = store.Block = null;

        void Require(bool value, string label) { if (!value) throw new InvalidOperationException(label); checks.Add(label); }
        static async Task RequireRefusalAsync(Func<Task> action)
        { try { await action(); } catch (Exception) { return; } throw new InvalidOperationException("Preference failure became success"); }
    }
    private sealed class Source : IMessagePreferenceStore
    {
        internal MessagePreferences Current = new(); internal int Writes, Reads; internal bool Fail;
        internal TaskCompletionSource? Started, Block;
        public Task<MessagePreferences> ReadAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); Reads++; return Task.FromResult(Current); }
        public async Task<bool> SaveAsync(MessagePreferences original, MessagePreferences next, CancellationToken token)
        {
            Writes++; Started?.TrySetResult(); if (Block is { } pending) await pending.Task.WaitAsync(token);
            if (Fail) throw new PublishedFailure(); token.ThrowIfCancellationRequested(); Current = next; return true;
        }
    }
    private sealed class PublishedFailure : Exception, ISqlDiagnosticFailure { public bool SqlDiagnosticPublished => true; }
    private static T Find<T>(DependencyObject root, string id) where T : DependencyObject
    {
        if (root is T match && AutomationProperties.GetAutomationId(root) == id) return match;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependency) { try { return Find<T>(dependency, id); } catch (KeyNotFoundException) { } }
        if (root is Visual || root is System.Windows.Media.Media3D.Visual3D)
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
                { try { return Find<T>(VisualTreeHelper.GetChild(root, index), id); } catch (KeyNotFoundException) { } }
        throw new KeyNotFoundException(id);
    }
    private static async Task WaitAsync(Func<bool> condition)
    { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)); while (!condition()) await Task.Delay(10, deadline.Token); }
}
