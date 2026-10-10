using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Imageless desktop chooser borrowing the native renderer and owning its print child and preparation.</summary>
public sealed class NativeElectronicFormPrintDesktop(IElectronicFormPrintFactsReader readProvider, IElectronicFormPrintRenderer reportRenderer,
    IEditingArtifactRenderer artifactRenderer, IPrinterCatalog printerCatalog, bool allowSubmission,
    Func<ElectronicFormPrintTemplate, bool> supportPredicate,
    Func<Window, ElectronicFormPrintFacts, ElectronicFormPrintTemplate, ElectronicFormPrintPreparation, CancellationToken, Task<Window>> printWindowFactory,
    ILoggerFactory loggingFactory, Func<ValueTask>? releaseResources = null,
    Func<ElectronicFormPrintTemplate, string?>? unavailableReason = null)
{
    private readonly IElectronicFormPrintFactsReader reader = readProvider;
    private readonly IElectronicFormPrintRenderer producer = reportRenderer;
    private readonly IEditingArtifactRenderer artifacts = artifactRenderer;
    private readonly IPrinterCatalog printers = printerCatalog;
    private readonly bool submissionEnabled = allowSubmission;
    private readonly Func<ElectronicFormPrintTemplate, bool> supported = supportPredicate;
    private readonly Func<Window, ElectronicFormPrintFacts, ElectronicFormPrintTemplate, ElectronicFormPrintPreparation, CancellationToken, Task<Window>> createPrintWindow = printWindowFactory;
    private readonly ILoggerFactory logging = loggingFactory;
    private readonly Func<ValueTask>? releaseOwnedResources = releaseResources;
    private readonly Func<ElectronicFormPrintTemplate, string?>? supportReason = unavailableReason;
    /// <summary>Reads the native source and constructs an owned chooser; no renderer, printer or audit runs during construction.</summary>
    public async Task<Window> CreateAsync(Window owner, DocumentReadContext origin, int documentId, int actorId, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var facts = await reader.ReadAsync(origin, documentId, actorId, deadline.Token) ?? throw new DeliveryRefusalException(DeliveryIssue.Denied);
        facts.Validate(); if (facts.Origin != origin || facts.Document.DocumentId != documentId || facts.Document.ActorId != actorId)
            throw new DeliveryRefusalException(DeliveryIssue.Denied);
        token.ThrowIfCancellationRequested(); return new FormPrintWindow(owner, facts, this);
    }
    private sealed class FormPrintWindow : Window
    {
        private readonly NativeElectronicFormPrintDesktop desktop;
        private readonly ElectronicFormPrintChoiceViewModel model;
        private readonly ElectronicFormPrintFacts facts;
        private readonly ILogger log;
        private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Window? child; private Task? childClosed; private ElectronicFormPrintPreparation? preparation;
        private bool resourcesReleased;
        private Task? preparationRelease;
        private bool allowClose; private Task? shutdown;
        internal FormPrintWindow(Window owner, ElectronicFormPrintFacts facts, NativeElectronicFormPrintDesktop desktop)
        {
            LegacyParityVisuals.Dialog(this); this.desktop = desktop; this.facts = facts; log = desktop.logging.CreateLogger<NativeElectronicFormPrintDesktop>();
            model = new(facts.Templates, desktop.supported, OpenAsync, desktop.supportReason); DataContext = model; Owner = owner;
            Title = "Печать электронной формы"; Width = 650; Height = 320; MinWidth = 520; MinHeight = 280; ShowInTaskbar = false;
            DesktopLanguagePresentation.Mark(this, TitleProperty);
            WindowStartupLocation = WindowStartupLocation.CenterOwner; AutomationProperties.SetAutomationId(this, "ElectronicForm.Print.Window");
            var root = new StackPanel { Margin = new Thickness(16) }; Content = root;
            var label = DialogCaptions.Static(new TextBlock { Text = "Выберите печатную форму.", Margin = new Thickness(0, 0, 0, 8) }, TextBlock.TextProperty);
            DesktopLanguagePresentation.Mark(label, TextBlock.TextProperty); root.Children.Add(label);
            root.Children.Add(new TextBlock { Text = "#" + facts.Document.DocumentId });
            var choice = new ComboBox { ItemsSource = model.Templates, DisplayMemberPath = nameof(ElectronicFormPrintTemplate.Name), MinHeight = 30 };
            AutomationProperties.SetAutomationId(choice, "ElectronicForm.Print.Template");
            DialogCaptions.Associate(choice, label, "Выберите печатную форму.");
            choice.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(model.Selected)) { Mode = BindingMode.TwoWay }); root.Children.Add(choice);
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) };
            AutomationProperties.SetAutomationId(status, "ElectronicForm.Print.Status"); root.Children.Add(status);
            var buttons = new WrapPanel(); root.Children.Add(buttons);
            var open = FeatureVisuals.Button("Подготовить…", "ElectronicForm.Print.Prepare", model.OpenAsync); buttons.Children.Add(open);
            open.IsDefault = true; DesktopLanguagePresentation.Mark(open, ContentControl.ContentProperty);
            var cancel = FeatureVisuals.Button("Отменить подготовку", "ElectronicForm.Print.Cancel", () => { model.Cancel(); return Task.CompletedTask; });
            DesktopLanguagePresentation.Mark(cancel, ContentControl.ContentProperty); buttons.Children.Add(cancel);
            var close = FeatureVisuals.Button("Закрыть", "ElectronicForm.Print.Close", () => { Close(); return Task.CompletedTask; }); close.IsCancel = true; buttons.Children.Add(close);
            DesktopLanguagePresentation.Mark(close, ContentControl.ContentProperty);
            model.PropertyChanged += (_, _) =>
            {
                open.IsEnabled = model.CanOpen; cancel.IsEnabled = model.IsBusy; choice.IsEnabled = !model.IsBusy && child is null;
                DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, model.Status);
            };
            model.Selected = model.Templates.FirstOrDefault(); open.IsEnabled = model.CanOpen;
            if (model.Templates.IsEmpty) DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, "Для этой электронной формы сервер не вернул печатных шаблонов.");
            Loaded += (_, _) => choice.Focus();
            PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; if (!DialogEscape.ClosePopup(this)) Close(); } };
            Closed += (_, _) => closed.TrySetResult();
        }
        private async Task OpenAsync(ElectronicFormPrintTemplate selected, CancellationToken token)
        {
            preparationRelease = null;
            try
            {
                preparation = await ElectronicFormPrintPreparation.OpenAsync(facts, selected, desktop.reader, desktop.producer,
                    desktop.artifacts, desktop.printers, desktop.submissionEnabled, token, log);
                token.ThrowIfCancellationRequested(); child = await desktop.createPrintWindow(this, facts, selected, preparation, token);
                var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); childClosed = completion.Task;
                child.Closed += async (_, _) =>
                {
                    completion.TrySetResult();
                    try { await ReleasePreparationAsync(); }
                    catch (Exception error)
                    {
                        try { log.LogWarning("Electronic form print {DocumentId} preparation release failed: {ExceptionType}", facts.Document.DocumentId, error.GetType().Name); } catch { }
                        DesktopLanguagePresentation.SetStatic(this, TitleProperty, "Освобождение ресурсов не завершено. Повторите закрытие.");
                    }
                };
                if (child.Owner != this) throw new InvalidOperationException("Print child ownership was not registered.");
                token.ThrowIfCancellationRequested(); child.Show();
            }
            catch (Exception error)
            {
                try { log.LogWarning("Electronic form print {DocumentId}/{FormId} construction failed: {ExceptionType}", facts.Document.DocumentId, selected.FormId, error.GetType().Name); } catch { }
                await ReleaseAsync(); throw;
            }
        }
        private async Task ReleaseAsync()
        {
            if (child is not null)
            {
                child.Close(); if (childClosed is not null) await childClosed.WaitAsync(TimeSpan.FromMinutes(3)); child = null;
            }
            await ReleasePreparationAsync();
        }
        private Task ReleasePreparationAsync()
        {
            if (preparationRelease is { IsCompleted: false } or { IsCompletedSuccessfully: true }) return preparationRelease;
            return preparationRelease = DisposeAsync();
            async Task DisposeAsync()
            {
                if (preparation is not { } owned) return;
                await owned.DisposeAsync(); preparation = null;
            }
        }
        private Task CloseOwnedAsync()
        {
            if (shutdown is not null) return shutdown;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = done.Task; _ = DrainAsync(); return shutdown;
            async Task DrainAsync()
            {
                try
                {
                    await model.DisposeAsync(); await ReleaseAsync();
                    if (!resourcesReleased && desktop.releaseOwnedResources is { } release)
                    { await release(); resourcesReleased = true; }
                    await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); await closed.Task; done.TrySetResult();
                }
                catch (Exception error) { shutdown = null; done.TrySetException(error); }
            }
        }
        protected override async void OnClosing(CancelEventArgs args)
        {
            base.OnClosing(args); if (allowClose) return; args.Cancel = true;
            try { await CloseOwnedAsync(); }
            catch (Exception error)
            {
                DesktopLanguagePresentation.SetStatic(this, TitleProperty, "Освобождение ресурсов не завершено. Повторите закрытие.");
                try { log.LogWarning("Electronic form print {DocumentId} close failed: {ExceptionType}", facts.Document.DocumentId, error.GetType().Name); } catch { }
            }
        }
    }
}
